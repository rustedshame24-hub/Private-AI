using System.Globalization;
using System.Text.Json;
using PrivateAI.SharedKernel.Charts;
using PrivateAI.SharedKernel.Tools;
using PrivateAI.Sources.Querying;

namespace PrivateAI.Sources.Connectors;

/// <summary>
/// A chart drawn from a remote tool's structured result: its <c>rows</c>, one bar or slice each, named by the label
/// column and sized by the value column the connector file maps. The numbers are the remote system's, copied by code;
/// the model only asks for the chart.
/// </summary>
public static class ConnectorChart
{
    /// <summary>Most slices of a pie; more cannot be told apart, so they are drawn as bars.</summary>
    public const int MaxPieSlices = QueryResultChart.MaxPieSlices;

    /// <summary>Most bars; a chart that needs more is not drawn.</summary>
    public const int MaxCategories = 40;

    private const string RowsProperty = "rows";

    /// <summary>The chart, and what the model is told about it; the note is set when it could not be drawn as asked.</summary>
    /// <param name="kind">What was asked for: "pie", "bar", "line".</param>
    /// <param name="structured">The tool's structured result, with its rows in <c>rows</c>.</param>
    /// <param name="per">What the rows are per, for the title; <c>null</c> when that is not known.</param>
    /// <param name="overTime">Whether the rows follow each other in time, so a line can go along them.</param>
    public static (MessageChart? Chart, string? Note) Build(
        ConnectorChartMapping mapping, string kind, JsonElement? structured, string? per = null, bool overTime = false)
    {
        ArgumentNullException.ThrowIfNull(mapping);

        if (ChartWords.Read(kind) is not { } asked)
        {
            return NotDrawn($"a chart is a pie, bars or a line, not '{kind}'");
        }

        if (structured is not { ValueKind: JsonValueKind.Object } result)
        {
            return NotDrawn("the system gave no data to draw");
        }

        if (!result.TryGetProperty(RowsProperty, out var rows) || rows.ValueKind != JsonValueKind.Array || rows.GetArrayLength() == 0)
        {
            return NotDrawn("the system returned no rows");
        }

        if (rows.GetArrayLength() > MaxCategories)
        {
            return NotDrawn(string.Create(CultureInfo.InvariantCulture,
                $"it would need {rows.GetArrayLength()} bars, more than {MaxCategories}; ask the user to narrow the question"));
        }

        var categories = new List<string>();
        var values = new List<int>();
        foreach (var row in rows.EnumerateArray())
        {
            if (Label(row, mapping.Label) is not { } label)
            {
                return NotDrawn($"a row has no '{mapping.Label}'");
            }

            if (Value(row, mapping.Value) is not { } value)
            {
                return NotDrawn($"a row has no '{mapping.Value}' that is a whole number of 0 or more");
            }

            categories.Add(label);
            values.Add(value);
        }

        var name = mapping.Title ?? mapping.Value;
        var title = per is null ? name : $"{name} per {per}";
        var series = new[] { new ChartSeries(name, values) };
        var (why, because) = asked switch
        {
            ChartKind.Pie when categories.Count > MaxPieSlices => (string.Create(CultureInfo.InvariantCulture, $"not a pie: {categories.Count} slices could not be told apart"), OtherChart.TooManySlices(categories.Count)),
            ChartKind.Line when !overTime => ("not a line: a line shows how something goes over time", OtherChart.NotAlongTime(per)),
            ChartKind.Line when categories.Count < 2 => ("not a line: a line needs two points in time, and there is one", OtherChart.OneMoment),
            _ => ((string?)null, (string?)null),
        };
        // A row has one number, so there is nothing to put side by side.
        var drawn = why is not null || asked == ChartKind.GroupedBar ? ChartKind.Bar : asked;
        return (new MessageChart(drawn, title, categories, series) { Unit = mapping.Unit, Note = because }, why is null ? null : $"The chart is drawn as bars, {why}. Tell the user so.");
    }

    /// <summary>The number of a result of one row, in the unit the file says it has; <c>null</c> for more rows, or when the file says no unit.</summary>
    public static KeyNumber? OnlyNumber(ConnectorChartMapping mapping, JsonElement? structured)
    {
        ArgumentNullException.ThrowIfNull(mapping);

        return mapping.Unit is { } unit
            && structured is { ValueKind: JsonValueKind.Object } result
            && result.TryGetProperty(RowsProperty, out var rows) && rows.ValueKind == JsonValueKind.Array && rows.GetArrayLength() == 1
            && Value(rows[0], mapping.Value) is { } value
                ? KeyNumber.Of(value, unit)
                : null;
    }

    private static (MessageChart? Chart, string? Note) NotDrawn(string reason) =>
        (null, $"No chart was drawn: {reason}. Tell the user so, and answer from the data.");

    private static string? Label(JsonElement row, string column)
    {
        if (row.ValueKind != JsonValueKind.Object || !row.TryGetProperty(column, out var value))
        {
            return null;
        }

        var label = value.ValueKind switch
        {
            JsonValueKind.String => value.GetString(),
            JsonValueKind.Number => value.GetRawText(),
            _ => null,
        };
        return string.IsNullOrWhiteSpace(label) ? null : label;
    }

    private static int? Value(JsonElement row, string column) =>
        row.ValueKind == JsonValueKind.Object
        && row.TryGetProperty(column, out var value)
        && value.ValueKind == JsonValueKind.Number
        && value.TryGetInt32(out var number)
        && number >= 0
            ? number
            : null;
}
