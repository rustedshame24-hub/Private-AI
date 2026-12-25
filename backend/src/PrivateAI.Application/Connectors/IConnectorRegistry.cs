using PrivateAI.SharedKernel.Tools;

namespace PrivateAI.Application.Connectors;

/// <summary>The systems registered by connector files, and their tools.</summary>
public interface IConnectorRegistry
{
    /// <summary>Every registered system, as an answer source; registered does not mean reachable.</summary>
    IReadOnlyList<ConnectorSource> Sources { get; }

    /// <summary>
    /// The tools of a connector; <c>null</c> when the system cannot be used right now (unreachable, or none of its
    /// tools is active) or the id is unknown. Connects when it has not yet.
    /// </summary>
    Task<IChatToolbox?> ToolboxAsync(string connectorId, CancellationToken cancellationToken);
}
