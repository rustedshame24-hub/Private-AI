using Mediator;

namespace PrivateAI.Sources.Connectors.ListConnectors;

/// <summary>Which systems are registered by connector files, and which of their tools are offered?</summary>
public sealed record ListConnectorsQuery : IQuery<IReadOnlyList<ConnectorStatus>>;
