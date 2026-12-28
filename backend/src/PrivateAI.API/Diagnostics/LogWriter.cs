using PrivateAI.Infrastructure.Persistence.Logs;

namespace PrivateAI.API.Diagnostics;

/// <summary>
/// Saves the rows of the log tables in the background, several at once, so no answer waits for them. Rows that cannot be
/// saved are lost, with a warning: this log is for finding out what went wrong, not an audit.
/// </summary>
internal sealed partial class LogWriter(LogBuffer waiting, ILogStore store, ILogger<LogWriter> logger) : BackgroundService
{
    private const int RowsPerSave = 200;

    // Well within the time the host gives its services to stop.
    private static readonly TimeSpan SaveTimeout = TimeSpan.FromSeconds(10);

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        try
        {
            while (true)
            {
                await SaveAsync(await waiting.TakeAsync(RowsPerSave, stoppingToken));
            }
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
        {
            // The rows of the last questions.
            while (waiting.TakeWaiting(RowsPerSave) is { Count: > 0 } last && await SaveAsync(last))
            {
            }
        }
    }

    /// <summary>Not given up when the application stops: the rows taken out are nowhere else.</summary>
    /// <returns>False when the rows are lost.</returns>
    private async Task<bool> SaveAsync(IReadOnlyList<LogEntry> entries)
    {
        if (waiting.TakeDropped() is > 0 and var dropped)
        {
            LogDropped(logger, dropped);
        }

        using var limit = new CancellationTokenSource(SaveTimeout);
        try
        {
            await store.SaveAsync(entries, limit.Token);
            return true;
        }
        catch (Exception exception)
        {
            // Whatever went wrong: the log must not stop, and the next rows may well be saved.
            LogLost(logger, entries.Count, exception);
            return false;
        }
    }

    [LoggerMessage(EventId = 1, Level = LogLevel.Warning, Message = "{Count} rows of the diagnostic log could not be saved and are lost")]
    private static partial void LogLost(ILogger logger, int count, Exception exception);

    [LoggerMessage(
        EventId = 2, Level = LogLevel.Warning, Message = "{Count} rows of the diagnostic log were dropped: they came faster than they could be saved")]
    private static partial void LogDropped(ILogger logger, int count);
}
