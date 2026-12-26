using PrivateAI.SharedKernel.Tools;

namespace PrivateAI.Sources.Connectors;

/// <summary>
/// Compares the tools a system offers with its connector file: only a tool the file allows, whose definition still has
/// the pinned fingerprint, whose parameters are flat and which the vendor does not mark as changing data, is offered
/// to the model. Every other one gets the reason why not.
/// </summary>
internal static class ConnectorToolReview
{
    private const string NotReachedYet = "The system has not been reached yet.";
    private const string MarkedAsChanging = "The system marks it as changing data. Only tools that read data are offered.";

    /// <summary>The tools of the file, before the system was reached for the first time.</summary>
    public static IReadOnlyList<ConnectorToolStatus> NotReached(ConnectorDefinition definition) =>
        [.. definition.Tools.OrderBy(tool => tool.Key, StringComparer.Ordinal)
            .Select(tool => new ConnectorToolStatus(tool.Key, null, null, Active: false, NotReachedYet, null, tool.Value.Sha256))];

    public static (IReadOnlyList<ActiveTool> Active, IReadOnlyList<ConnectorToolStatus> Statuses) Review(
        ConnectorDefinition definition, IReadOnlyList<RemoteTool> offered)
    {
        var active = new List<ActiveTool>();
        var statuses = new List<ConnectorToolStatus>();
        foreach (var (name, settings) in definition.Tools.OrderBy(tool => tool.Key, StringComparer.Ordinal))
        {
            if (offered.FirstOrDefault(tool => tool.Name == name) is not { } tool)
            {
                statuses.Add(new(name, null, null, Active: false, "The system does not offer this tool.", null, settings.Sha256));
                continue;
            }

            var sha256 = ToolDefinitionHash.Compute(tool);
            var (parameters, unsupported) = ToolParameters.Read(tool.InputSchema);
            var reason = (tool.MarkedEffect, settings.Sha256) switch
            {
                (ToolEffect.ChangesData, _) => MarkedAsChanging,
                (_, null) => "Not pinned yet. Check its description and parameters, then copy its sha256 into the connector file.",
                (_, var pinned) when pinned != sha256 => "Its definition changed since it was pinned. Check it again before pinning the new sha256.",
                _ => unsupported ?? ChartClash(settings, parameters!),
            };
            statuses.Add(new(
                name, tool.Description, parameters?.Select(ToolParameters.ToChatParameter).ToList(), reason is null, reason, sha256, settings.Sha256));
            if (reason is null)
            {
                active.Add(new ActiveTool(tool, parameters!, settings.Chart));
            }
        }

        // Shown so they can be pinned; never offered.
        foreach (var tool in offered.Where(tool => !definition.Tools.ContainsKey(tool.Name)).OrderBy(tool => tool.Name, StringComparer.Ordinal))
        {
            var parameters = ToolParameters.Read(tool.InputSchema).Parameters;
            statuses.Add(new(
                tool.Name,
                tool.Description,
                parameters?.Select(ToolParameters.ToChatParameter).ToList(),
                Active: false,
                tool.MarkedEffect == ToolEffect.ChangesData ? MarkedAsChanging : "Not in the connector file. Add it to 'tools' to use it.",
                ToolDefinitionHash.Compute(tool),
                PinnedSha256: null));
        }

        return (active, statuses);
    }

    // The model asks for a chart with an argument of that name, so the tool's own would be lost.
    private static string? ChartClash(ConnectorToolSettings settings, IReadOnlyList<ConnectorParameter> parameters) =>
        settings.Chart is not null && parameters.Any(parameter => parameter.Name == ConnectorToolbox.ChartArgument)
            ? $"It has its own '{ConnectorToolbox.ChartArgument}' parameter, which clashes with the chart mapping in the connector file."
            : null;
}
