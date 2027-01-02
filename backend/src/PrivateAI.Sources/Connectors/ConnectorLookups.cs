using PrivateAI.SharedKernel.Tools;
using PrivateAI.Sources.Connectors.Rest;

namespace PrivateAI.Sources.Connectors;

/// <summary>How what was looked up in a connected system is shown. Only the connector file is needed, so also while the system is down.</summary>
public static class ConnectorLookups
{
    public static ILookupView Of(ConnectorDefinition definition) => definition switch
    {
        McpConnectorDefinition mcp => new McpLookups(mcp),
        RestConnectorDefinition rest => new RestLookups(rest),
        _ => throw new ArgumentException($"There is no way to show the lookups of a connector of type '{definition?.Type}'.", nameof(definition)),
    };

    /// <summary>
    /// The place of each value in the lists of a file, for its color. Only of lists with as many values as there are colors: of a longer
    /// one, some would never have a color. The first list that has a value decides.
    /// </summary>
    internal static Dictionary<string, int> Places(IEnumerable<IReadOnlyList<string>> lists, int colors) =>
        lists.Where(values => values.Count <= colors)
            .SelectMany(values => values.Select((value, index) => (Value: value, Place: index + 1)))
            .DistinctBy(value => value.Value, StringComparer.OrdinalIgnoreCase)
            .ToDictionary(value => value.Value, value => value.Place, StringComparer.OrdinalIgnoreCase);

    /// <summary>"rak A", also when the value says itself what it is: "rak A", "prioritas tinggi".</summary>
    internal static string Labelled(string label, string value) =>
        value.StartsWith(label, StringComparison.OrdinalIgnoreCase) ? value : $"{label} {value}";
}
