using System.Globalization;
using PrivateAI.SharedKernel.Charts;
using PrivateAI.SharedKernel.Tools;

namespace PrivateAI.Sources.Connectors;

/// <summary>
/// What was looked up in a system that brings its own tools: "Stok per rak, barang BX-1, 1–31 Des 2026: 8 baris". The arguments are the
/// system's, so they are written with the words the connector file has for them, and as they are where it has none.
/// </summary>
internal sealed class McpLookups(McpConnectorDefinition definition) : ILookupView
{
    private const string AnyRecords = "baris";

    private readonly Dictionary<string, int> _places = ConnectorLookups.Places(
        definition.Tools.Values.SelectMany(tool => tool.Words.Values).Distinct().Select(list => (IReadOnlyList<string>)[.. list.Values.Select(known => known.Value)]),
        ChartColors.Count);

    public int? PlaceOf(string value) => _places.TryGetValue(value, out var place) ? place : null;

    public bool ListsRecords(string tool) => definition.Tools.TryGetValue(tool, out var settings) && settings.Chart is null;

    public LookupText? Describe(Lookup lookup)
    {
        ArgumentNullException.ThrowIfNull(lookup);

        if (!definition.Tools.TryGetValue(lookup.Tool, out var tool) || tool.Shown is not { } shown)
        {
            return LookupText.AsCalled(lookup);
        }

        var given = lookup.Arguments.Where(argument => !ToolParameters.IsNothing(argument.Value)).ToDictionary(StringComparer.Ordinal);
        var title = shown.Title;
        if (tool.Chart?.By is { } by && given.Remove(by, out var group))
        {
            title = $"{title} per {tool.Words[by].NameOf(group)}";
        }

        given.Remove(ConnectorToolbox.ChartArgument); // the chart is there to see
        var period = PeriodOf(tool, given);
        var narrowed = given.Select(argument => tool.Words.TryGetValue(argument.Key, out var list)
            ? list.IsYesOrNo ? list.Label : ConnectorLookups.Labelled(list.Label, list.NameOf(argument.Value))
            : $"{argument.Key} {argument.Value}").ToList();
        if (narrowed.Count == 0 && title == shown.Title)
        {
            title = shown.All ?? title;
        }

        IEnumerable<string> parts = [title, .. narrowed, .. period is { } days ? [LookupText.Period(days.From, days.To)] : (string[])[]];
        return new LookupText($"{string.Join(", ", parts)}: {LookupText.Found(lookup, shown.Counts ?? AnyRecords)}", period?.From, period?.To);
    }

    /// <summary>The days of the period, taken out of the arguments; <c>null</c> when they are not both there as dates.</summary>
    private static (DateOnly From, DateOnly To)? PeriodOf(ConnectorToolSettings tool, Dictionary<string, string> given)
    {
        if (tool.Period is not { } period || Day(period.From) is not { } from || Day(period.To) is not { } to)
        {
            return null;
        }

        given.Remove(period.From);
        given.Remove(period.To);
        return (from, to);

        DateOnly? Day(string argument) =>
            given.TryGetValue(argument, out var text) && DateOnly.TryParseExact(text, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var day) ? day : null;
    }
}
