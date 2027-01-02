using System.Globalization;
using PrivateAI.SharedKernel.Charts;

namespace PrivateAI.Sources.Querying;

/// <summary>
/// The chart of a <see cref="QueryResult{T}"/>, when one was asked for: per one field a pie (counts only, at most
/// <see cref="MaxPieSlices"/> slices, or the smallest folded into one more when the catalog says so), bars, or a line along
/// time; per two fields stacked bars, bars side by side or a line per value of the second. What could not be drawn as asked is
/// drawn another way, and the note says so for the model to pass on.
/// </summary>
internal static class QueryResultChart
{
    /// <summary>Most slices of a pie, apart from the one the smallest are folded into; more cannot be told apart.</summary>
    public const int MaxPieSlices = 6;

    /// <summary>Most points of a line: every day of a year.</summary>
    public const int MaxPoints = 366;

    /// <summary>More lines than colors cannot be told apart.</summary>
    private const int MaxLines = ChartColors.Count;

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
                ? Split(catalog, result, table, asked, maxCategories)
                : (null, "No chart was drawn: only counts can be drawn per two fields; tell the user, and give the values below.");
        }

        var notes = new List<string>(result.Spec.ChartNotes);
        var kind = asked == ChartKind.GroupedBar ? ChartKind.Bar : asked; // one thing per group: nothing to put side by side
        string? because = null;
        if (kind == ChartKind.Line && !IsALine(table, notes, out because))
        {
            kind = ChartKind.Bar;
        }

        maxCategories = kind == ChartKind.Line ? MaxPoints : maxCategories;

        // Counts keep the empty groups between others when they fit; a condition is drawn for every group, also at 0.
        var rows = table.Rows.Where(row => measure.Kind switch
        {
            MeasureKind.Count => row.Members.Count > 0 || table.Rows.Count <= maxCategories,
            MeasureKind.CountWhere or MeasureKind.Distinct => row.Members.Count > 0,
            _ => row.Value is not null,
        }).ToList();
        if (rows.Count == 0)
        {
            return (null, NothingRecorded(catalog));
        }

        if (rows.Count > maxCategories)
        {
            return (null, TooManyBars(rows.Count, maxCategories));
        }

        if (kind == ChartKind.Pie && measure.Kind is not (MeasureKind.Count or MeasureKind.CountWhere))
        {
            notes.Add(measure.Kind switch
            {
                MeasureKind.Percent => "A pie chart shows parts of a whole, not a percentage of each group, so a bar chart was drawn.",
                MeasureKind.Distinct => $"A pie chart shows parts of a whole, and one {catalog.Distinct!.Noun} can be in several groups, so a bar chart was drawn.",
                _ => "A pie chart shows parts of a whole, not averages or extremes, so a bar chart was drawn.",
            });
            because = OtherChart.NoPartsOfAWhole;
            kind = ChartKind.Bar;
        }

        var labels = rows.Select(row => row.Label).ToList();
        var values = rows.Select(row => Drawn(measure, row)).ToList();
        if (kind == ChartKind.Pie)
        {
            var slices = rows.Select((row, index) => (row.Label, Value: values[index])).Where(slice => slice.Value > 0).ToList();
            if (slices.Count == 0)
            {
                return (null, "No chart was drawn: every slice would be 0. Tell the user so.");
            }

            if (slices.Count > MaxPieSlices && catalog.FoldsPieSlices)
            {
                slices = Folded(slices, table.Field);
            }
            else if (slices.Count > MaxPieSlices)
            {
                notes.Add(string.Create(CultureInfo.InvariantCulture, $"A pie chart would have {slices.Count} slices, so a bar chart was drawn."));
                because = OtherChart.TooManySlices(slices.Count);
                kind = ChartKind.Bar;
                slices = [.. table.Rows.Where(row => row.Members.Count > 0 || table.Rows.Count <= maxCategories).Select(row => (row.Label, Drawn(measure, row)))];
            }

            labels = [.. slices.Select(slice => slice.Label)];
            values = [.. slices.Select(slice => slice.Value)];
        }

        var series = measure.Kind switch
        {
            MeasureKind.Count => QueryTitle.Capital(catalog.Noun),
            MeasureKind.CountWhere => QueryTitle.Capital(measure.Condition!.Label),
            MeasureKind.Distinct => QueryTitle.Capital(catalog.Distinct!.Noun),
            _ => QueryTitle.Of(catalog, measure),
        };
        if (measure.IsNumber && rows.Any(row => row.Value!.Value % 1 != 0))
        {
            notes.Add($"The {(kind == ChartKind.Line ? "points" : "bars")} are rounded to whole numbers; give the exact values from the lines below.");
        }

        var chart = new MessageChart(kind, QueryTitle.Of(catalog, measure, [table.Field]), labels, [new ChartSeries(series, values)])
        {
            Unit = Unit(catalog, measure),
            IsTimeOfDay = measure.Field?.IsTimeOfDay ?? false,
            Note = because,
        };
        return (chart, Drawn(chart, result, notes));
    }

    /// <summary>What the values are; <c>null</c> where the number says it, such as a year or a time of day.</summary>
    private static string? Unit<T>(FieldCatalog<T> catalog, Measure<T> measure) => measure.Kind switch
    {
        MeasureKind.Count or MeasureKind.CountWhere => catalog.Noun,
        MeasureKind.Distinct => catalog.Distinct!.Noun,
        MeasureKind.Percent => "%",
        _ => measure.Field!.Unit is { Length: > 0 } unit ? unit : null,
    };

    /// <summary>What a group's bar or slice shows: its count (weighted), what meets the condition, or a value rounded to a whole number.</summary>
    private static int Drawn<T>(Measure<T> measure, GroupRow<T> row) => measure.Kind switch
    {
        MeasureKind.Count => row.Count,
        MeasureKind.CountWhere or MeasureKind.Distinct => row.Value!.Part,
        _ => (int)Math.Round(row.Value!.Value, MidpointRounding.AwayFromZero),
    };

    /// <summary>
    /// The <see cref="MaxPieSlices"/> largest slices in their own order, and one more for the rest: "Lainnya (2
    /// departemen)". Ties at the cut keep the first in order.
    /// </summary>
    private static List<(string Label, int Value)> Folded<T>(List<(string Label, int Value)> slices, Field<T> field)
    {
        var kept = slices.Select((slice, index) => (slice, index))
            .OrderByDescending(pair => pair.slice.Value)
            .ThenBy(pair => pair.index)
            .Take(MaxPieSlices)
            .OrderBy(pair => pair.index)
            .Select(pair => pair.slice)
            .ToList();
        var rest = slices.Except(kept).ToList();
        kept.Add((string.Create(CultureInfo.InvariantCulture, $"Lainnya ({rest.Count} {field.Label})"), rest.Sum(slice => slice.Value)));
        return kept;
    }

    /// <summary>Whether what was counted is along time, and more than one moment of it; the note tells the model why not, and <paramref name="because"/> the user.</summary>
    private static bool IsALine<T>(GroupTable<T> table, List<string> notes, out string? because)
    {
        because = null;
        var why = !table.Field.IsOverTime ? $"A line chart shows how something goes over time, and {table.Field.Label} is not about time, so a bar chart was drawn."
            : table.Rows.Count(row => row.Members.Count > 0) < 2 ? $"A line needs two points in time, and there is one {table.Field.Label}, so a bar chart was drawn."
            : null;
        if (why is not null)
        {
            notes.Add(why);
            because = table.Field.IsOverTime ? OtherChart.OneMoment : OtherChart.NotAlongTime(table.Field.Label);
        }

        return why is null;
    }

    private static (MessageChart?, string?) Split<T>(FieldCatalog<T> catalog, QueryResult<T> result, GroupTable<T> table, ChartKind asked, int maxCategories)
    {
        var rows = table.Rows.Where(row => row.Members.Count > 0).ToList();
        var columns = table.Columns.Select((label, index) => (Label: label, Index: index))
            .Where(column => rows.Any(row => row.Split[column.Index].Count > 0))
            .ToList();
        if (columns.Count == 0)
        {
            return (null, NothingRecorded(catalog));
        }

        var notes = new List<string>(result.Spec.ChartNotes);
        var kind = asked;
        string? because = null;
        if (kind == ChartKind.Pie)
        {
            notes.Add("A pie chart shows one split only, so a stacked bar chart was drawn.");
            because = OtherChart.SeveralSplits;
            kind = ChartKind.Bar;
        }
        else if (kind == ChartKind.Line && columns.Count > MaxLines)
        {
            notes.Add(string.Create(CultureInfo.InvariantCulture, $"A line chart would have {columns.Count} lines, which cannot be told apart, so a stacked bar chart was drawn."));
            because = OtherChart.TooManyLines(columns.Count);
            kind = ChartKind.Bar;
        }
        else if (kind == ChartKind.Line && !IsALine(table, notes, out because))
        {
            kind = ChartKind.Bar;
        }

        if (rows.Count > (kind == ChartKind.Line ? MaxPoints : maxCategories))
        {
            return (null, TooManyBars(rows.Count, maxCategories));
        }

        var chart = new MessageChart(
            kind,
            QueryTitle.Of(catalog, result.Spec.Measure, [table.Field, table.Second!]),
            [.. rows.Select(row => row.Label)],
            [.. columns.Select(column => new ChartSeries(column.Label, [.. rows.Select(row => catalog.Weigh(row.Split[column.Index]))]))])
        {
            Unit = Unit(catalog, result.Spec.Measure),
            Note = because,
        };
        return (chart, Drawn(chart, result, notes));
    }

    private static string NothingRecorded<T>(FieldCatalog<T> catalog) =>
        $"No chart was drawn: what it should show is not recorded for any of these {catalog.Items.Plural}. Tell the user so.";

    private static string TooManyBars(int bars, int most) => string.Create(CultureInfo.InvariantCulture,
        $"No chart was drawn: it would need {bars} bars, more than {most}; ask the user to narrow the question.");

    /// <summary>
    /// The title as the model is told it, with what the data was narrowed to: "Jumlah barang per umur (rak A)". The user is told that
    /// above the chart, in their own language.
    /// </summary>
    private static string Titled<T>(string title, QueryResult<T> result) =>
        result.Filters.Count > 0 ? $"{title} ({string.Join(", ", result.Filters)})" : title;

    private static string Drawn<T>(MessageChart chart, QueryResult<T> result, List<string> notes)
    {
        var kind = chart.Kind switch
        {
            ChartKind.Pie => "pie",
            ChartKind.Line => "line",
            ChartKind.GroupedBar => "grouped bar",
            _ => chart.Series.Count > 1 ? "stacked bar" : "bar",
        };
        return string.Join("\n", notes.Append($"A {kind} chart \"{Titled(chart.Title, result)}\" of the data below was drawn for the user."));
    }
}
