using System.Collections.Concurrent;
using PrivateAI.Application.Snapshots;

namespace PrivateAI.Infrastructure.Snapshots;

/// <summary>
/// <see cref="ISnapshotStore"/> in the API's memory: lost when the API restarts, after which the first question asks
/// the source again. Register one instance for the application. A Redis or PostgreSQL store (JSON per key) can take
/// its place without changing <see cref="SnapshotCache"/>.
/// </summary>
internal sealed class InMemorySnapshotStore : ISnapshotStore
{
    private readonly ConcurrentDictionary<string, object> _snapshots = new(StringComparer.Ordinal);

    public Task<Snapshot<T>?> GetAsync<T>(string key, CancellationToken cancellationToken) =>
        Task.FromResult(_snapshots.TryGetValue(key, out var kept) ? kept as Snapshot<T> : null);

    public Task SetAsync<T>(string key, Snapshot<T> snapshot, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(snapshot);
        _snapshots[key] = snapshot;
        return Task.CompletedTask;
    }
}
