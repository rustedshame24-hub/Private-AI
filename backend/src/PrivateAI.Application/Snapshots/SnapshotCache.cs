using System.Collections.Concurrent;

namespace PrivateAI.Application.Snapshots;

/// <summary>
/// Gives whole data sets from a source at most once a day, for every kind of data: the first request after the date
/// changes (in the server's time zone) asks the source again, every other request gets the kept snapshot.
/// </summary>
/// <remarks>
/// <para>When the source fails and an earlier snapshot exists, that snapshot is given with
/// <see cref="Snapshot{T}.IsStale"/> set, and the source is not asked again until <see cref="SnapshotOptions.RetryAfter"/>
/// has passed. Without an earlier snapshot the source's exception is passed on. The source logs its own failures.</para>
/// <para>Requests for one key that arrive together ask the source once. Keep one instance for the application.</para>
/// </remarks>
public sealed class SnapshotCache(ISnapshotStore store, SnapshotOptions options, TimeProvider timeProvider)
{
    private readonly ConcurrentDictionary<string, SemaphoreSlim> _gates = new(StringComparer.Ordinal);
    private readonly ConcurrentDictionary<string, DateTimeOffset> _failedAt = new(StringComparer.Ordinal);

    /// <summary>The snapshot under <paramref name="key"/>, asking <paramref name="fetch"/> for a fresh one when needed.</summary>
    /// <exception cref="OperationCanceledException">The request was cancelled.</exception>
    public async Task<Snapshot<T>> GetAsync<T>(
        string key, Func<CancellationToken, Task<IReadOnlyList<T>>> fetch, CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(key);
        ArgumentNullException.ThrowIfNull(fetch);

        if (Usable(key, await store.GetAsync<T>(key, cancellationToken)) is { } kept)
        {
            return kept;
        }

        var gate = _gates.GetOrAdd(key, _ => new SemaphoreSlim(1, 1));
        await gate.WaitAsync(cancellationToken);
        try
        {
            // Another request may have refreshed it while this one waited.
            var earlier = await store.GetAsync<T>(key, cancellationToken);
            if (Usable(key, earlier) is { } refreshed)
            {
                return refreshed;
            }

            return await FetchAsync(key, fetch, earlier, cancellationToken);
        }
        finally
        {
            gate.Release();
        }
    }

    private async Task<Snapshot<T>> FetchAsync<T>(
        string key, Func<CancellationToken, Task<IReadOnlyList<T>>> fetch, Snapshot<T>? earlier, CancellationToken cancellationToken)
    {
        IReadOnlyList<T> items;
        try
        {
            items = await fetch(cancellationToken);
        }
        catch (Exception) when (earlier is not null && !cancellationToken.IsCancellationRequested)
        {
            // The source logged why; the answer says from which day the data is.
            _failedAt[key] = timeProvider.GetUtcNow();
            return earlier with { IsStale = true };
        }

        var snapshot = new Snapshot<T>(items, timeProvider.GetUtcNow());
        await store.SetAsync(key, snapshot, cancellationToken);
        _failedAt.TryRemove(key, out _);
        return snapshot;
    }

    /// <summary>The kept snapshot when it may be given without asking the source, otherwise null.</summary>
    private Snapshot<T>? Usable<T>(string key, Snapshot<T>? kept)
    {
        if (kept is null)
        {
            return null;
        }

        if (LocalDay(kept.FetchedAt) == LocalDay(timeProvider.GetUtcNow()))
        {
            return kept;
        }

        return _failedAt.TryGetValue(key, out var failedAt) && timeProvider.GetUtcNow() - failedAt < options.RetryAfter
            ? kept with { IsStale = true }
            : null;
    }

    private DateOnly LocalDay(DateTimeOffset moment) =>
        DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(moment, timeProvider.LocalTimeZone).DateTime);
}
