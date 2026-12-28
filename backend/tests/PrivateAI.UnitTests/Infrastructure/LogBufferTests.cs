using PrivateAI.Infrastructure.Persistence.Logs;

namespace PrivateAI.UnitTests.Infrastructure;

/// <summary>The rows waiting to be saved: adding one never waits, and too many never fill the memory.</summary>
public sealed class LogBufferTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Rows_are_given_in_order_and_not_more_than_asked_for()
    {
        var waiting = new LogBuffer();
        foreach (var operation in (string[])["1", "2", "3"])
        {
            waiting.Add(Row(operation));
        }

        Assert.Equal(["1", "2"], Operations(await waiting.TakeAsync(2, Ct)));
        Assert.Equal(["3"], Operations(await waiting.TakeAsync(2, Ct)));
        Assert.Empty(waiting.TakeWaiting(2));
        Assert.Equal(0, waiting.TakeDropped());
    }

    [Fact]
    public async Task When_it_is_full_the_oldest_make_room_and_are_counted()
    {
        var waiting = new LogBuffer(capacity: 2);
        foreach (var operation in (string[])["1", "2", "3", "4"])
        {
            waiting.Add(Row(operation));
        }

        Assert.Equal(["3", "4"], Operations(await waiting.TakeAsync(10, Ct)));
        Assert.Equal(2, waiting.TakeDropped());
        Assert.Equal(0, waiting.TakeDropped()); // told once
    }

    [Fact]
    public async Task Waiting_for_a_row_can_be_stopped()
    {
        using var stopped = new CancellationTokenSource(TimeSpan.FromMilliseconds(30));

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => new LogBuffer().TakeAsync(1, stopped.Token));
    }

    internal static ConnectorCallEntry Row(string operation) => new()
    {
        CreatedAt = new(2026, 12, 28, 9, 0, 0, TimeSpan.Zero),
        Connector = "gudang",
        Type = "rest",
        Operation = operation,
        Outcome = "Answered",
        DurationMs = 12,
        Attempt = 1,
    };

    internal static IEnumerable<string> Operations(IEnumerable<LogEntry> entries) => entries.Cast<ConnectorCallEntry>().Select(entry => entry.Operation);
}
