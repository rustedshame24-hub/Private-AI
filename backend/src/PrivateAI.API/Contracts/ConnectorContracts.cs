using PrivateAI.Application.Connectors;

namespace PrivateAI.API.Contracts;

/// <summary>A system registered by a connector file, as it is now. Never its token.</summary>
/// <param name="Connected">Whether the system answered the last time it was asked for its tools.</param>
internal sealed record ConnectorResponse(string Id, string Label, string Type, bool Connected, IReadOnlyList<ConnectorToolResponse> Tools)
{
    public static ConnectorResponse From(ConnectorStatus status) =>
        new(status.Id, status.Label, status.Type, status.Connected, [.. status.Tools.Select(ConnectorToolResponse.From)]);
}

/// <summary>One tool of a connector: offered to the model, or why not.</summary>
/// <param name="Description">The system's description; null when it does not offer the tool, or was not reached.</param>
/// <param name="Parameters">What the model fills in; null when unknown or not flat.</param>
/// <param name="Reason">Why it is not offered; null when it is.</param>
/// <param name="Sha256">The fingerprint of the definition the system offers now: copy it into the connector file to pin the tool.</param>
/// <param name="PinnedSha256">The fingerprint in the connector file.</param>
internal sealed record ConnectorToolResponse(
    string Name,
    string? Description,
    IReadOnlyList<ConnectorToolParameterResponse>? Parameters,
    bool Active,
    string? Reason,
    string? Sha256,
    string? PinnedSha256)
{
    public static ConnectorToolResponse From(ConnectorToolStatus tool) =>
        new(
            tool.Name,
            tool.Description,
            tool.Parameters?.Select(parameter => new ConnectorToolParameterResponse(parameter.Name, parameter.Description, parameter.Required)).ToList(),
            tool.Active,
            tool.Reason,
            tool.Sha256,
            tool.PinnedSha256);
}

/// <summary>One parameter as the model sees it: the allowed values and the format are part of its description.</summary>
internal sealed record ConnectorToolParameterResponse(string Name, string Description, bool Required);
