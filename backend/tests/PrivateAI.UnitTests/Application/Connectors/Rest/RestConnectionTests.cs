using PrivateAI.Sources.Connectors;
using PrivateAI.Sources.Connectors.Rest;

namespace PrivateAI.UnitTests.Application.Connectors.Rest;

/// <summary>When a system with a REST API is asked for its rows, and what happens when it cannot give them.</summary>
public sealed class RestConnectionTests
{
    private const string Items = "barang";

    private readonly FixedTimeProvider _clock = new(new(2026, 12, 26, 9, 0, 0, TimeSpan.Zero));
    private readonly FakeRowFeed _system = new(WarehouseFile.Item("B-01", "Kardus", "A", new DateOnly(2019, 3, 1)));
    private readonly RecordingConnectorCallLog _calls = new();
    private RestConnection? _connection;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    /// <summary>Asks again at most twice, and leaves the system alone for a minute after two failed fetches in a row.</summary>
    private RestConnection Connection => _connection ??= new RestConnection(
        WarehouseFile.Read() with { FailurePolicy = new ConnectorFailurePolicy(Retries: 2, FailuresBeforePause: 2, Pause: TimeSpan.FromMinutes(1)) },
        _system,
        TestConnectors.DailyCopies(_clock),
        _calls,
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
    public async Task Every_time_it_is_asked_is_written_down_with_the_attempt_it_was()
    {
        _system.Fail(RemoteToolServerError.Failed, times: 1, httpStatus: 503);

        await Connection.RowsAsync(Items, Ct);
        await Connection.RowsAsync(Items, Ct); // the day's copy: nothing was asked

        Assert.All(_calls.Calls, call => Assert.Equal(("gudang", "rest", "barang"), (call.ConnectorId, call.Type, call.Operation)));
        Assert.Equal(
            [(ConnectorCallOutcome.Failed, 503, null, null, 1), (ConnectorCallOutcome.Answered, null, 1, 1, 2)],
            _calls.Calls.Select(call => (call.Outcome, call.HttpStatus, call.RowCount, call.PageCount, call.Attempt)));
    }

    /// <summary>Nothing went to the system, so there is no call to write down.</summary>
    [Fact]
    public async Task While_it_is_left_alone_nothing_is_written_down()
    {
        _system.Fail(RemoteToolServerError.TimedOut);
        await FailedAsync();
        await FailedAsync();
        Assert.Equal([ConnectorCallOutcome.TimedOut, ConnectorCallOutcome.TimedOut], _calls.Calls.Select(call => call.Outcome));

        await FailedAsync();

        Assert.Equal(2, _calls.Calls.Count);
    }

    [Fact]
    public async Task A_question_that_is_cancelled_is_written_down_as_stopped()
    {
        using var stopped = new CancellationTokenSource();
        var log = new RecordingConnectorCallLog();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => log.MakeAsync(
            new ConnectorCall("gudang", "rest", Items),
            _clock,
            async () =>
            {
                await stopped.CancelAsync();
                stopped.Token.ThrowIfCancellationRequested();
                return 0;
            },
            (call, _) => call));

        Assert.Equal(ConnectorCallOutcome.Stopped, Assert.Single(log.Calls).Outcome);
    }

    [Fact]
    public async Task It_is_connected_once_it_gave_its_rows()
    {
        Assert.False(Connection.Status.Connected);

        await Connection.RowsAsync(Items, Ct);

        Assert.True(Connection.Status.Connected);
        Assert.Null(Connection.Status.Failure);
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
        Assert.True(Connection.Status.Connected);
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
        Assert.Same(failure, Connection.Status.Failure);
        Assert.False(Connection.Status.Connected);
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
        Assert.False(Connection.Status.Connected);
        Assert.Equal(RemoteToolServerError.Unreachable, Connection.Status.Failure?.Error);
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
        Assert.True(Connection.Status.Connected);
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
    public async Task Its_state_names_the_tools_of_the_file_which_are_offered_whether_or_not_it_answers()
    {
        _system.Fail(RemoteToolServerError.Unauthorized);

        await Connection.ConnectAsync(Ct);

        var status = Connection.Status;
        Assert.Equal(("gudang", "Gudang", "rest", false), (status.Id, status.Label, status.Type, status.Connected));
        Assert.Equal(RemoteToolServerError.Unauthorized, status.Failure?.Error);
        Assert.Equal(["daftar_barang", "jumlah_barang", "bantuan_barang"], status.Tools.Select(tool => tool.Name));
        Assert.All(status.Tools, tool => Assert.True(tool is { Active: true, Reason: null, Sha256: null, PinnedSha256: null, Description: not null }));
        Assert.Equal(["per", "hitung", "jenis", "barang", "rak", "umur"], status.Tools[1].Parameters!.Select(parameter => parameter.Name));
        Assert.NotNull(await Connection.ToolboxAsync([], Ct));
    }

    [Fact]
    public async Task Connecting_fetches_the_rows_so_the_first_question_finds_them()
    {
        await Connection.ConnectAsync(Ct);
        await Connection.RowsAsync(Items, Ct);

        Assert.Single(_system.Asked);
        Assert.True(Connection.Status.Connected);
    }

    [Fact]
    public async Task A_question_that_is_cancelled_is_not_counted_as_a_failure()
    {
        using var cancelled = new CancellationTokenSource();
        await cancelled.CancelAsync();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => Connection.RowsAsync(Items, cancelled.Token));

        Assert.Null(Connection.Status.Failure);
    }

    private Task<RemoteToolServerException> FailedAsync() =>
        Assert.ThrowsAsync<RemoteToolServerException>(() => Connection.RowsAsync(Items, Ct));
}
