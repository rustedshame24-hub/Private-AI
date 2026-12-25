using PrivateAI.SharedKernel.Tools;

namespace PrivateAI.Application.Connectors;

/// <summary>No system is registered: the chat answers from its built-in sources only.</summary>
public sealed class NoConnectors : IConnectorRegistry
{
    public static NoConnectors Instance { get; } = new();

    private NoConnectors()
    {
    }

    public IReadOnlyList<ConnectorSource> Sources => [];

    public Task<IChatToolbox?> ToolboxAsync(string connectorId, CancellationToken cancellationToken) =>
        Task.FromResult<IChatToolbox?>(null);
}
