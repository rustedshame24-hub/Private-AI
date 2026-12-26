using PrivateAI.SharedKernel.Tools;

namespace PrivateAI.Sources.Connectors;

/// <summary>What is known about one connector right now, for GET /api/connectors, the health check, the log and the check.</summary>
/// <param name="Connected">Whether the system answered the last time it was asked for its tools.</param>
/// <param name="Failure">Why it is not connected; <c>null</c> when it is, or was not tried yet.</param>
public sealed record ConnectorStatus(
    string Id, string Label, string Type, bool Connected, IReadOnlyList<ConnectorToolStatus> Tools, RemoteToolServerException? Failure);

/// <summary>One tool of a connector: offered to the model, or why not.</summary>
/// <param name="Description">The vendor's description; <c>null</c> when the system does not offer the tool, or was not reached.</param>
/// <param name="Parameters">What the model would fill in; <c>null</c> when unknown or not flat.</param>
/// <param name="Reason">Why it is not offered; <c>null</c> when it is.</param>
/// <param name="Sha256">The fingerprint of the definition the system offers now: copy it into the file to pin the tool.</param>
/// <param name="PinnedSha256">The fingerprint in the connector file.</param>
public sealed record ConnectorToolStatus(
    string Name,
    string? Description,
    IReadOnlyList<ChatToolParameter>? Parameters,
    bool Active,
    string? Reason,
    string? Sha256,
    string? PinnedSha256);
