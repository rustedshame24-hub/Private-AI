using System.Threading.Channels;

namespace PrivateAI.Infrastructure.Persistence.Logs;

/// <summary>
/// The rows waiting to be saved. Adding one never waits and never fails, so the log cannot slow an answer down or break it.
/// It holds a limited number: while the database cannot be reached the oldest make room for the newest, and are counted.
/// </summary>
public sealed class LogBuffer
{
    /// <summary>Some thousands of questions; a few megabytes.</summary>
    public const int DefaultCapacity = 10_000;

    private readonly Channel<LogEntry> _waiting;
    private int _dropped;

    public LogBuffer(int capacity = DefaultCapacity) =>
        _waiting = Channel.CreateBounded<LogEntry>(
            new BoundedChannelOptions(capacity) { FullMode = BoundedChannelFullMode.DropOldest, SingleReader = true },
            _ => Interlocked.Increment(ref _dropped));

    public void Add(LogEntry entry) => _waiting.Writer.TryWrite(entry);

    /// <summary>Waits for a row, and gives it with those behind it, at most <paramref name="most"/>.</summary>
    /// <exception cref="OperationCanceledException">Nothing came before the token was cancelled.</exception>
    public async Task<IReadOnlyList<LogEntry>> TakeAsync(int most, CancellationToken cancellationToken)
    {
        await _waiting.Reader.WaitToReadAsync(cancellationToken);
        return TakeWaiting(most);
    }

    /// <summary>The rows waiting now, the oldest first, at most <paramref name="most"/>.</summary>
    public IReadOnlyList<LogEntry> TakeWaiting(int most)
    {
        var entries = new List<LogEntry>();
        while (entries.Count < most && _waiting.Reader.TryRead(out var entry))
        {
            entries.Add(entry);
        }

        return entries;
    }

    /// <summary>How many rows made room for newer ones since this was last asked.</summary>
    public int TakeDropped() => Interlocked.Exchange(ref _dropped, 0);
}

/// <summary>Where the rows are saved.</summary>
public interface ILogStore
{
    Task SaveAsync(IReadOnlyList<LogEntry> entries, CancellationToken cancellationToken);
}
