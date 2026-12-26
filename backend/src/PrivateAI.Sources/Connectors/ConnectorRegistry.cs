using PrivateAI.SharedKernel.Tools;

namespace PrivateAI.Sources.Connectors;

/// <summary>The systems registered by connector files, each with its own connection (<see cref="ConnectorConnection"/>).</summary>
/// <remarks>
/// A system that cannot be reached is not an error of the application: its questions are answered with "cannot be
/// reached", and it is tried again after the pause its file sets (<see cref="ConnectorFailurePolicy"/>).
/// </remarks>
public sealed class ConnectorRegistry : IAsyncDisposable
{
    private readonly IReadOnlyList<ConnectorConnection> _connections;

    public ConnectorRegistry(IReadOnlyList<ConnectorDefinition> definitions, IRemoteToolServerFactory servers, TimeProvider clock)
    {
        ArgumentNullException.ThrowIfNull(definitions);

        _connections = [.. definitions.Select(definition => new ConnectorConnection(definition, servers, clock))];
    }

    /// <summary>Every connector as it is now; never the token.</summary>
    public IReadOnlyList<ConnectorStatus> Statuses => [.. _connections.Select(connection => connection.Status)];

    /// <summary>
    /// The tools of a connector; <c>null</c> when the system cannot be used right now (unreachable, or none of its
    /// tools is active) or the id is unknown. Connects when it has not yet.
    /// </summary>
    public async Task<IChatToolbox?> ToolboxAsync(string connectorId, CancellationToken cancellationToken) =>
        _connections.FirstOrDefault(candidate => candidate.Definition.Id == connectorId) is { } connection
            ? await connection.ToolboxAsync(cancellationToken)
            : null;

    /// <summary>Connects every system once, at the start, so its state is known before the first question.</summary>
    public async Task ConnectAllAsync(CancellationToken cancellationToken)
    {
        foreach (var connection in _connections)
        {
            await connection.ToolboxAsync(cancellationToken);
        }
    }

    public async ValueTask DisposeAsync()
    {
        foreach (var connection in _connections)
        {
            await connection.DisposeAsync();
        }
    }
}
