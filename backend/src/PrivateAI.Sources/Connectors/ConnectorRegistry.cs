using PrivateAI.SharedKernel.Chat;
using PrivateAI.SharedKernel.Tools;
using PrivateAI.Sources.Connectors.Rest;
using PrivateAI.Sources.Snapshots;

namespace PrivateAI.Sources.Connectors;

/// <summary>The systems registered by connector files, each with its own connection (<see cref="IConnectorConnection"/>).</summary>
/// <remarks>
/// A system that cannot be reached is not an error of the application: its questions are answered with "cannot be
/// reached", and it is tried again after the pause its file sets (<see cref="ConnectorFailurePolicy"/>).
/// </remarks>
public sealed class ConnectorRegistry : IAsyncDisposable
{
    private readonly IReadOnlyList<IConnectorConnection> _connections;

    /// <param name="servers">Opens the connections to the systems that speak MCP.</param>
    /// <param name="rows">Fetches the rows of the systems with a REST API, which <paramref name="cache"/> keeps for the day.</param>
    public ConnectorRegistry(
        IReadOnlyList<ConnectorDefinition> definitions, IRemoteToolServerFactory servers, IRestRowFeed rows, SnapshotCache cache,
        IConnectorCallLog calls, TimeProvider clock)
    {
        ArgumentNullException.ThrowIfNull(definitions);

        _connections = [.. definitions.Select(IConnectorConnection (definition) => definition switch
        {
            McpConnectorDefinition mcp => new ConnectorConnection(mcp, servers, calls, clock),
            RestConnectorDefinition rest => new RestConnection(rest, rows, cache, calls, clock),
            _ => throw new ArgumentException($"There is no connection for a connector of type '{definition.Type}'.", nameof(definitions)),
        })];
    }

    /// <summary>Every connector as it is now; never the token.</summary>
    public IReadOnlyList<ConnectorStatus> Statuses => [.. _connections.Select(connection => connection.Status)];

    /// <summary>
    /// The tools of a connector; <c>null</c> when there are none to offer now (the system is unreachable, or none of its
    /// tools is active) or the id is unknown. Connects when that is needed for it.
    /// </summary>
    /// <param name="offered">Every source that can be asked now, for what is said about the others.</param>
    public async Task<IChatToolbox?> ToolboxAsync(
        string connectorId, IReadOnlyCollection<SourceId> offered, CancellationToken cancellationToken) =>
        Find(connectorId) is { } connection ? await connection.ToolboxAsync(offered, cancellationToken) : null;

    /// <summary>Connects one system, so its state is known; nothing when the id is unknown.</summary>
    public async Task ConnectAsync(string connectorId, CancellationToken cancellationToken)
    {
        if (Find(connectorId) is { } connection)
        {
            await connection.ConnectAsync(cancellationToken);
        }
    }

    /// <summary>Connects every system once, at the start, so its state is known before the first question.</summary>
    public async Task ConnectAllAsync(CancellationToken cancellationToken)
    {
        foreach (var connection in _connections)
        {
            await connection.ConnectAsync(cancellationToken);
        }
    }

    public async ValueTask DisposeAsync()
    {
        foreach (var connection in _connections.OfType<IAsyncDisposable>())
        {
            await connection.DisposeAsync();
        }
    }

    private IConnectorConnection? Find(string connectorId) => _connections.FirstOrDefault(connection => connection.Id == connectorId);
}
