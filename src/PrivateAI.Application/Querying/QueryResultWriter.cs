using System.Globalization;
using System.Text;

namespace PrivateAI.Application.Querying;

/// <summary>
/// A <see cref="QueryResult{T}"/> as text for the model: one line per item with every detail, or one line per group with
/// its count, share and names. Every number and percentage is worked out by the code; the model only copies them.
/// </summary>
internal static class QueryResultWriter
{
    /// <summary>How a list of items starts ("The HR system lists "); the answer round's instructions look for it.</summary>
    public static string ListHeading<T>(FieldCatalog<T> catalog) => $"{Capital(catalog.Source)} lists ";

    /// <summary>How counts per group start ("Employees per "); the answer round's instructions look for it.</summary>
    public static string GroupHeading<T>(FieldCatalog<T> catalog) => $"{Capital(catalog.Items.Plural)} per ";

    /// <param name="maxItems">Most items written with their details or names; more are only counted.</param>
    public static string Write<T>(FieldCatalog<T> catalog, QueryResult<T> result, QueryContext context, int maxItems)
    {
        ArgumentNullException.ThrowIfNull(catalog);
        ArgumentNullException.ThrowIfNull(result);

        var text = new StringBuilder();
        foreach (var note in result.Notes)
        {
            text.AppendLine(note);
        }

        var matching = result.Filters.Count > 0 ? $" matching {string.Join(" and ", result.Filters)}" : string.Empty;
        if (result.Matches.Count == 0)
        {
            text.AppendLine(matching.Length > 0
                ? $"No {catalog.Items.Singular} in {catalog.Source} matches {string.Join(" and ", result.Filters)}."
                : $"{Capital(catalog.Source)} lists no {catalog.Items.Plural}.");
        }
        else if (result.Groups is { } table)
        {
            WriteGroups(text, catalog, result, table, matching, context, maxItems);
        }
        else if (!result.Spec.Measure.IsCount)
        {
            WriteOverall(text, catalog, result, matching);
        }
        else
        {
            WriteRows(text, catalog, result, matching, context, maxItems);
        }

        return text.ToString().TrimEnd();
    }

    private static void WriteRows<T>(
        StringBuilder text, FieldCatalog<T> catalog, QueryResult<T> result, string matching, QueryContext context, int maxItems)
    {
        var (rows, total) = (result.Rows, result.Matches.Count);
        text.Append(CultureInfo.InvariantCulture, $"{ListHeading(catalog)}{total} {Noun(catalog, total)}{matching}{catalog.ListNote}");
        if (result.Spec.Sort is { } sort)
        {
            text.Append(CultureInfo.InvariantCulture, $". Sorted by {sort.Field.Label}, {sort.Field.Direction(sort.HighFirst)}");
        }

        if (rows.Count < total)
        {
            var ties = rows.Count > result.Spec.Limit ? " (more than asked: they are tied)" : string.Empty;
            text.Append(rows.Count == 1 ? "; only the first is listed" : string.Create(CultureInfo.InvariantCulture, $"; the first {rows.Count} are listed{ties}"));
        }

        text.AppendLine(":");

        // Measured with llama3.1:8b, and again with qwen3:8b (2 of 2): for "siapa karyawan yng kerja sudah lebih 2 tahun"
        // it named only the 3 longest serving of the 6 listed, also with a rule to name every one. A fact naming them
        // all, as the answer to the question, is copied.
        if ((matching.Length > 0 || rows.Count < total) && rows.Count > 1 && rows.Count <= maxItems)
        {
            var who = string.Join(", ", rows.Select(catalog.Name));
            text.AppendLine(rows.Count == total
                ? string.Create(CultureInfo.InvariantCulture, $"All {rows.Count} of them match the question: {who}.")
                : string.Create(CultureInfo.InvariantCulture, $"The {rows.Count} listed: {who}."));
        }

        foreach (var item in rows.Take(maxItems))
        {
            var details = result.Annotations.Select(annotate => annotate(item)).OfType<string>().ToList();
            text.AppendLine(CultureInfo.InvariantCulture,
                $"- {catalog.Line(item, context)}{(details.Count > 0 ? "; " + string.Join("; ", details) : string.Empty)}");
        }

        if (rows.Count > maxItems)
        {
            text.AppendLine(CultureInfo.InvariantCulture,
                $"Only the first {maxItems} of {rows.Count} {catalog.Items.Plural} are listed; ask the user to narrow the question.");
        }
    }

    private static void WriteOverall<T>(StringBuilder text, FieldCatalog<T> catalog, QueryResult<T> result, string matching)
    {
        var measure = result.Spec.Measure;
        var field = measure.Field!;
        var total = result.Matches.Count;
        if (result.Overall is not { } value)
        {
            text.AppendLine(CultureInfo.InvariantCulture, $"{Capital(field.Label)} is not known for any of the {total} {Noun(catalog, total)}{matching}.");
            return;
        }

        var unknown = value.Counted < total ? $" ({total - value.Counted} without a known {field.Label} are left out)" : string.Empty;
        text.AppendLine(measure.Kind == MeasureKind.Average
            ? $"Average {field.Label} of the {total} {Noun(catalog, total)}{matching}: {field.WithUnit(value.Value)}{unknown}."
            : $"{Extreme(measure)} {field.Label} of the {total} {Noun(catalog, total)}{matching}: {field.WithUnit(value.Value)}, " +
              $"{string.Join("; ", value.Holders.Select(catalog.Identify))}{unknown}.");
    }

    private static void WriteGroups<T>(
        StringBuilder text, FieldCatalog<T> catalog, QueryResult<T> result, GroupTable<T> table, string matching, QueryContext context, int maxItems)
    {
        var measure = result.Spec.Measure;
        var total = result.Matches.Count;
        var per = table.Second is { } second ? $"{table.Field.Label} and {second.Label}" : table.Field.Label;
        var explained = new[] { table.Field, table.Second }.OfType<NumberField<T>>().Select(field => field.Explain(context)).OfType<string>().ToList();
        var explain = explained.Count > 0 ? $" ({string.Join("; ", explained)})" : string.Empty;
        text.AppendLine(measure.Kind switch
        {
            MeasureKind.Count => $"{GroupHeading(catalog)}{per}{explain}{matching}, {total} in total:",
            MeasureKind.Average => $"Average {measure.Field!.Label} per {per}{explain}{matching}, {total} {Noun(catalog, total)} in total:",
            _ => $"{Extreme(measure)} {measure.Field!.Label} per {per}{explain}{matching}, {total} {Noun(catalog, total)} in total:",
        });

        var withNames = total <= maxItems;
        foreach (var row in table.Rows.Where(row => row.Members.Count > 0))
        {
            text.AppendLine(CultureInfo.InvariantCulture, $"- {row.Label}: {GroupLine(catalog, measure, table, row, withNames)}");
        }

        // Measured with qwen3:8b: of 12 lines per year of service, mostly 0, it left out the last one. Only groups with
        // someone get a line; the empty ones are said once, and so is the last group.
        var empty = table.Rows.Where(row => row.Members.Count == 0).Select(row => row.Label).ToList();
        if (empty.Count > 0)
        {
            text.AppendLine(CultureInfo.InvariantCulture,
                $"Nobody is in {string.Join(", ", empty)} (0 {catalog.Noun} each). The last {table.Field.Label} group is {table.Rows.Last(row => row.Members.Count > 0).Label}.");
        }

        if (table.NotRecorded.Count > 0)
        {
            text.AppendLine(CultureInfo.InvariantCulture,
                $"{Capital(table.Field.Label)} not recorded: {Counted(catalog, table.NotRecorded, withNames)} ({table.NotRecordedPercent}%).");
        }

        if (table.Second is { } secondField && table.ColumnsNotRecorded.Count > 0)
        {
            text.AppendLine(CultureInfo.InvariantCulture,
                $"{Capital(secondField.Label)} not recorded: {Counted(catalog, table.ColumnsNotRecorded, withNames)}.");
        }

        if (!withNames)
        {
            text.AppendLine(CultureInfo.InvariantCulture, $"Names are left out: there are more than {maxItems} {catalog.Items.Plural}.");
        }
    }

    private static string GroupLine<T>(FieldCatalog<T> catalog, Measure<T> measure, GroupTable<T> table, GroupRow<T> row, bool withNames)
    {
        var count = string.Create(CultureInfo.InvariantCulture, $"{row.Members.Count} {catalog.Noun} ({row.Percent}%)");
        if (!measure.IsCount)
        {
            var field = measure.Field!;
            return row.Value switch
            {
                null => $"{count}, {field.Label} not known",
                { } value when measure.Kind == MeasureKind.Average =>
                    $"average {field.Label} {field.WithUnit(value.Value)}, {count}{Names(catalog, row.Members, withNames)}",
                { } value => $"{field.Label} {field.WithUnit(value.Value)}: {string.Join("; ", value.Holders.Select(catalog.Identify))}; {count}",
            };
        }

        if (table.Second is null)
        {
            return $"{count}{Names(catalog, row.Members, withNames)}";
        }

        var split = table.Columns
            .Select((column, index) => (Column: column, Members: row.Split[index]))
            .Where(cell => cell.Members.Count > 0)
            .Select(cell => $"{cell.Column}: {Counted(catalog, cell.Members, withNames)}");
        return $"{count}; {string.Join("; ", split)}";
    }

    /// <summary>"2 karyawan (Budi Santoso, NIK K-001; Siti Aminah, NIK K-002)", or "2 karyawan" without names.</summary>
    private static string Counted<T>(FieldCatalog<T> catalog, IReadOnlyList<T> items, bool withNames) =>
        withNames
            ? string.Create(CultureInfo.InvariantCulture, $"{items.Count} {catalog.Noun} ({string.Join("; ", items.Select(catalog.Identify))})")
            : string.Create(CultureInfo.InvariantCulture, $"{items.Count} {catalog.Noun}");

    private static string Names<T>(FieldCatalog<T> catalog, IReadOnlyList<T> items, bool withNames) =>
        withNames ? $": {string.Join("; ", items.Select(catalog.Identify))}" : string.Empty;

    private static string Noun<T>(FieldCatalog<T> catalog, int count) => count == 1 ? catalog.Items.Singular : catalog.Items.Plural;

    private static string Extreme<T>(Measure<T> measure) => measure.Kind == MeasureKind.Highest ? "Highest" : "Lowest";

    private static string Capital(string text) => text.Length == 0 ? text : char.ToUpperInvariant(text[0]) + text[1..];
}
