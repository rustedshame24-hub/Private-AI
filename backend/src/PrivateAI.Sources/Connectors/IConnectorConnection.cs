using PrivateAI.SharedKernel.Chat;
using PrivateAI.SharedKernel.Tools;

namespace PrivateAI.Sources.Connectors;

/// <summary>The connection to one system, whatever protocol it speaks. There is one per connector, for the application.</summary>
internal interface IConnectorConnection
{
    string Id { get; }

    /// <summary>The system as it is now; never the token.</summary>
    ConnectorStatus Status { get; }

    /// <summary>Reaches the system unless it is already reached or left alone; <see cref="Status"/> then says how it went.</summary>
    Task ConnectAsync(CancellationToken cancellationToken);

    /// <summary>The system's tools; <c>null</c> when there are none to offer now.</summary>
    /// <param name="offered">Every source that can be asked now, for what is said about the others.</param>
    Task<IChatToolbox?> ToolboxAsync(IReadOnlyCollection<SourceId> offered, CancellationToken cancellationToken);
}
