using Mediator;

namespace PrivateAI.Sources.Connectors.ListConnectors;

/// <summary>
/// A system not connected yet is tried first (at most once per <see cref="ConnectorRegistry.RetryAfter"/>), so the
/// list shows the state now, also right after the start, when the administrator reads it to pin the tools.
/// </summary>
public sealed class ListConnectorsHandler(ConnectorRegistry registry)
    : IQueryHandler<ListConnectorsQuery, IReadOnlyList<ConnectorStatus>>
{
    public async ValueTask<IReadOnlyList<ConnectorStatus>> Handle(ListConnectorsQuery query, CancellationToken cancellationToken)
    {
        await registry.ConnectAllAsync(cancellationToken);
        return registry.Statuses;
    }
}
