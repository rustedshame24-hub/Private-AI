using System.Globalization;
using PrivateAI.Application.Attendance;
using PrivateAI.Domain.Conversations;

namespace PrivateAI.Application.Querying;

/// <summary>
/// The chart of a <see cref="QueryResult{T}"/>, when one was asked for: per one field a pie (counts only, at most
/// <see cref="AttendanceChart.MaxPieSlices"/> slices) or bars; per two fields stacked bars. What could not be drawn as
/// asked is drawn another way, and the note says so for the model to pass on.
/// </summary>
internal static class QueryResultChart
{
    /// <summary>The chart and what the model is told about it; both null when no chart was asked for.</summary>
    /// <param name="maxCategories">Most bars or slices; a chart that needs more is not drawn.</param>
    public static (MessageChart? Chart, string? Note) Build<T>(FieldCatalog<T> catalog, QueryResult<T> result, int maxCategories)
    {
        ArgumentNullException.ThrowIfNull(catalog);
        ArgumentNullException.ThrowIfNull(result);

        if (result.Spec.Chart is not { } asked || result.Matches.Count == 0)
        {
            return (null, null);
        }

        if (result.Groups is not { } table)
        {
            return (null, $"No chart was drawn: a chart needs what to count by (per), one of {catalog.Names(field => field.CanGroup)}. Tell the user so.");
        }

        var measure = result.Spec.Measure;
        if (table.Second is not null)
        {
            return measure.IsCount
                ? Stacked(catalog, table, asked, maxCategories)
                : (null, "No chart was drawn: averages and extremes per two fields cannot be drawn; tell the user, and give the values below.");
        }

        var rows = table.Rows.Where(row => measure.IsCount ? row.Members.Count > 0 || table.Rows.Count <= maxCategories : row.Value is not null).ToList();
        if (rows.Count > maxCategories)
        {
            return (null, string.Create(CultureInfo.InvariantCulture,
                $"No chart was drawn: it would need {rows.Count} bars, more than {maxCategories}; ask the user to narrow the question."));
        }

        var notes = new List<string>();
        var kind = asked;
        if (kind == ChartKind.Pie && !measure.IsCount)
        {
            notes.Add("A pie chart shows parts of a whole, not averages or extremes, so a bar chart was drawn.");
            kind = ChartKind.Bar;
        }

        if (kind == ChartKind.Pie)
        {
            rows = [.. rows.Where(row => row.Members.Count > 0)];
            if (rows.Count > AttendanceChart.MaxPieSlices)
            {
                notes.Add(string.Create(CultureInfo.InvariantCulture, $"A pie chart would have {rows.Count} slices, so a bar chart was drawn."));
                kind = ChartKind.Bar;
                rows = [.. table.Rows.Where(row => row.Members.Count > 0 || table.Rows.Count <= maxCategories)];
            }
        }

        var field = measure.Field;
        var (title, series, values) = measure.Kind switch
        {
            MeasureKind.Count => ($"Jumlah {catalog.Noun} per {table.Field.Label}", Capital(catalog.Noun), rows.Select(row => row.Members.Count)),
            MeasureKind.Average => ($"Rata-rata {field!.Label} per {table.Field.Label}", $"Rata-rata {field.Label}", rows.Select(Rounded)),
            MeasureKind.Highest => ($"{Capital(field!.Label)} tertinggi per {table.Field.Label}", $"{Capital(field.Label)} tertinggi", rows.Select(Rounded)),
            _ => ($"{Capital(field!.Label)} terendah per {table.Field.Label}", $"{Capital(field.Label)} terendah", rows.Select(Rounded)),
        };
        if (!measure.IsCount && rows.Any(row => row.Value!.Value % 1 != 0))
        {
            notes.Add("The bars are rounded to whole numbers; give the exact values from the lines below.");
        }

        var chart = new MessageChart(kind, Titled(title, result), [.. rows.Select(row => row.Label)], [new ChartSeries(series, [.. values])]);
        return (chart, Drawn(chart, notes));
    }

    private static (MessageChart?, string?) Stacked<T>(FieldCatalog<T> catalog, GroupTable<T> table, ChartKind asked, int maxCategories)
    {
        var rows = table.Rows.Where(row => row.Members.Count > 0).ToList();
        var columns = table.Columns.Select((label, index) => (Label: label, Index: index))
            .Where(column => rows.Any(row => row.Split[column.Index].Count > 0))
            .ToList();
        if (rows.Count > maxCategories || columns.Count == 0)
        {
            return (null, string.Create(CultureInfo.InvariantCulture,
                $"No chart was drawn: it would need {rows.Count} bars, more than {maxCategories}; ask the user to narrow the question."));
        }

        var notes = asked == ChartKind.Pie ? new List<string> { "A pie chart shows one split only, so a stacked bar chart was drawn." } : [];
        var chart = new MessageChart(
            ChartKind.Bar,
            $"Jumlah {catalog.Noun} per {table.Field.Label} dan {table.Second!.Label}",
            [.. rows.Select(row => row.Label)],
            [.. columns.Select(column => new ChartSeries(column.Label, [.. rows.Select(row => row.Split[column.Index].Count)]))]);
        return (chart, Drawn(chart, notes));
    }

    private static int Rounded<T>(GroupRow<T> row) => (int)Math.Round(row.Value!.Value, MidpointRounding.AwayFromZero);

    /// <summary>The title, with what the data was narrowed to: "Jumlah karyawan per masa kerja (departemen Gudang)".</summary>
    private static string Titled<T>(string title, QueryResult<T> result) =>
        result.Filters.Count > 0 ? $"{title} ({string.Join(", ", result.Filters)})" : title;

    private static string Drawn(MessageChart chart, List<string> notes)
    {
        var kind = chart.Kind == ChartKind.Pie ? "pie" : chart.Series.Count > 1 ? "stacked bar" : "bar";
        return string.Join("\n", notes.Append($"A {kind} chart \"{chart.Title}\" of the data below was drawn for the user."));
    }

    private static string Capital(string text) => text.Length == 0 ? text : char.ToUpperInvariant(text[0]) + text[1..];
}
