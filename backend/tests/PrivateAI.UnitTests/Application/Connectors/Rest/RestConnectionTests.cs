using PrivateAI.Infrastructure.Snapshots;
using PrivateAI.Sources.Connectors;
using PrivateAI.Sources.Connectors.Rest;
using PrivateAI.Sources.Snapshots;

namespace PrivateAI.UnitTests.Application.Connectors.Rest;

/// <summary>When a system with a REST API is asked for its rows, and what happens when it cannot give them.</summary>
public sealed class RestConnectionTests
{
    private const string Items = "barang";

    private readonly FixedTimeProvider _clock = new(new(2026, 12, 26, 9, 0, 0, TimeSpan.Zero));
    private readonly FakeRowFeed _system = new();
    private RestConnection? _connection;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    /// <summary>Asks again at most twice, and leaves the system alone for a minute after two failed fetches in a row.</summary>
    private RestConnection Connection => _connection ??= new RestConnection(
        WarehouseFile.Read() with { FailurePolicy = new ConnectorFailurePolicy(Retries: 2, FailuresBeforePause: 2, Pause: TimeSpan.FromMinutes(1)) },
        _system,
        new SnapshotCache(new InMemorySnapshotStore(), new SnapshotOptions(), _clock),
        _clock);

    [Fact]
    public async Task The_system_is_asked_once_a_day()
    {
        await Connection.RowsAsync(Items, Ct);
        var again = await Connection.RowsAsync(Items, Ct);

        Assert.Equal(("api/barang", 1), (Assert.Single(_system.Asked), again.Items.Count));
        Assert.False(again.IsStale);

        _clock.Now = _clock.Now.AddDays(1);
        await Connection.RowsAsync(Items, Ct);

        Assert.Equal(2, _system.Asked.Count);
    }

    [Fact]
    public async Task It_is_connected_once_it_gave_its_rows()
    {
        Assert.False(Connection.IsConnected);

        await Connection.RowsAsync(Items, Ct);

        Assert.True(Connection.IsConnected);
        Assert.Null(Connection.Failure);
    }

    [Theory]
    [InlineData(RemoteToolServerError.Unreachable)]
    [InlineData(RemoteToolServerError.Failed)]
    public async Task A_hiccup_is_hidden_by_asking_again(RemoteToolServerError error)
    {
        _system.Fail(error, times: 2);

        var rows = await Connection.RowsAsync(Items, Ct);

        Assert.Single(rows.Items);
        Assert.Equal(3, _system.Asked.Count);
        Assert.True(Connection.IsConnected);
    }

    [Theory]
    [InlineData(RemoteToolServerError.TimedOut)]
    [InlineData(RemoteToolServerError.Unauthorized)]
    public async Task A_timeout_and_a_refused_key_are_not_repeated(RemoteToolServerError error)
    {
        _system.Fail(error);

        var failure = await FailedAsync();

        Assert.Equal(error, failure.Error);
        Assert.Single(_system.Asked);
        Assert.Same(failure, Connection.Failure);
        Assert.False(Connection.IsConnected);
    }

    [Fact]
    public async Task When_the_system_is_down_the_last_rows_are_used_with_their_day()
    {
        var fetchedAt = _clock.Now;
        await Connection.RowsAsync(Items, Ct);
        _clock.Now = _clock.Now.AddDays(1);
        _system.Fail(RemoteToolServerError.Unreachable);

        var rows = await Connection.RowsAsync(Items, Ct);

        Assert.True(rows.IsStale);
        Assert.Equal((fetchedAt, 1), (rows.FetchedAt, rows.Items.Count));
        Assert.False(Connection.IsConnected);
        Assert.Equal(RemoteToolServerError.Unreachable, Connection.Failure?.Error);
    }

    [Fact]
    public async Task A_system_that_keeps_failing_is_left_alone_for_a_while()
    {
        _system.Fail(RemoteToolServerError.TimedOut);
        await FailedAsync();
        await FailedAsync();
        Assert.Equal(2, _system.Asked.Count);

        var failure = await FailedAsync();

        Assert.Equal((RemoteToolServerError.TimedOut, 2), (failure.Error, _system.Asked.Count));

        _clock.Now = _clock.Now.AddMinutes(1);
        _system.Recover();

        Assert.Single((await Connection.RowsAsync(Items, Ct)).Items);
        Assert.True(Connection.IsConnected);
    }

    [Fact]
    public async Task After_the_pause_one_more_failure_is_enough_for_the_next()
    {
        _system.Fail(RemoteToolServerError.TimedOut);
        await FailedAsync();
        await FailedAsync();
        _clock.Now = _clock.Now.AddMinutes(1);

        await FailedAsync();
        await FailedAsync();

        Assert.Equal(3, _system.Asked.Count);
    }

    [Fact]
    public async Task A_question_that_is_cancelled_is_not_counted_as_a_failure()
    {
        using var cancelled = new CancellationTokenSource();
        await cancelled.CancelAsync();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => Connection.RowsAsync(Items, cancelled.Token));

        Assert.Null(Connection.Failure);
    }

    private Task<RemoteToolServerException> FailedAsync() =>
        Assert.ThrowsAsync<RemoteToolServerException>(() => Connection.RowsAsync(Items, Ct));

    private sealed class FakeRowFeed : IRestRowFeed
    {
        private RemoteToolServerError _error;
        private int _failuresLeft;

        /// <summary>The path of every list asked for.</summary>
        public List<string> Asked { get; } = [];

        public void Fail(RemoteToolServerError error, int times = int.MaxValue) => (_error, _failuresLeft) = (error, times);

        public void Recover() => _failuresLeft = 0;

        public Task<IReadOnlyList<RestRow>> FetchAllAsync(RestConnectorDefinition definition, RestData data, CancellationToken cancellationToken)
        {
            cancellationToken.ThrowIfCancellationRequested();
            Asked.Add(data.Path);
            return _failuresLeft-- > 0
                ? Task.FromException<IReadOnlyList<RestRow>>(new RemoteToolServerException(_error, "for the test"))
                : Task.FromResult<IReadOnlyList<RestRow>>([new RestRow(new Dictionary<string, string> { ["kode"] = "B-01" }, new Dictionary<string, DateOnly>())]);
        }
    }
}
