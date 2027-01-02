using System.Globalization;
using System.Text;

namespace PrivateAI.Sources.Querying;

/// <summary>
/// A <see cref="QueryResult{T}"/> as text for the model: one line per item with every detail, or one line per group with
/// its count, share and names. Every number and percentage is worked out by the code; the model only copies them.
/// </summary>
internal static class QueryResultWriter
{
    /// <summary>How a list of items starts ("The HR system lists "); the answer round's instructions look for it.</summary>
    public static string ListHeading<T>(FieldCatalog<T> catalog) => $"{Capital(catalog.Source)} lists ";

    /// <summary>How counts per group start ("Items per "); the answer round's instructions look for it.</summary>
    public static string GroupHeading<T>(FieldCatalog<T> catalog) => $"{Capital(catalog.Items.Plural)} per ";

    /// <summary>How every heading of values per group ends its count, whatever is counted or worked out; looked for like the others.</summary>
    public const string GroupTotal = " in total";

    /// <summary>Said after how many are listed, when there are more; not when the user sees the others in a table.</summary>
    public const string NarrowIt = "; ask the user to narrow the question";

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
            WriteOverall(text, catalog, result, matching, maxItems);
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
        text.Append(CultureInfo.InvariantCulture, $"{ListHeading(catalog)}{Among(catalog, result.Matches)}{total} {Noun(catalog, total)}{matching}{catalog.ListNote}");
        if (result.Spec.Sort is { Field: { } sortField } sort)
        {
            text.Append(CultureInfo.InvariantCulture, $". Sorted by {sortField.Label}, {sortField.Direction(sort.HighFirst)}");
        }

        if (rows.Count < total)
        {
            var ties = rows.Count > result.Spec.Limit ? " (more than asked: they are tied)" : string.Empty;
            text.Append(rows.Count == 1 ? "; only the first is listed" : string.Create(CultureInfo.InvariantCulture, $"; the first {rows.Count} are listed{ties}"));
        }

        text.AppendLine(":");

        // Measured with llama3.1:8b, and again with qwen3:8b (2 of 2): asked who had been there for more than 2 years, it
        // named only the 3 longest of the 6 listed, also with a rule to name every one. A fact naming them all, as the
        // answer to the question, is copied.
        if (catalog.NamesEveryMatch && (matching.Length > 0 || rows.Count < total) && rows.Count > 1 && rows.Count <= maxItems)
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
                $"Only the first {maxItems} of {rows.Count} {catalog.Items.Plural} are listed{NarrowIt}.");
        }
    }

    /// <summary>
    /// How many different ones the rows are about, when a row is not one of them, such as days of people. Measured with
    /// llama3.1:8b on two late days of one person: "2 orang" in 13 of 30 answers without it, 11 of 30 with "2 days of 1
    /// person", and 0 of 24 with the people named first.
    /// </summary>
    private static string Among<T>(FieldCatalog<T> catalog, IReadOnlyCollection<T> matches) =>
        catalog.Distinct is { } distinct
            ? string.Create(CultureInfo.InvariantCulture, $"{matches.Select(distinct.Key).Distinct(StringComparer.Ordinal).Count()} {distinct.Noun} with ")
            : string.Empty;

    private static void WriteOverall<T>(StringBuilder text, FieldCatalog<T> catalog, QueryResult<T> result, string matching, int maxItems)
    {
        var measure = result.Spec.Measure;
        var total = result.Total;
        if (measure.Kind == MeasureKind.Distinct && result.Overall is { } different)
        {
            var distinct = catalog.Distinct!;
            text.AppendLine(string.Create(CultureInfo.InvariantCulture,
                $"{different.Part} {distinct.Noun} among the {total} {Noun(catalog, total)}{matching}{Different(distinct, different.Holders, different.Part <= maxItems)}."));
            return;
        }

        if (measure.Condition is { } condition && result.Overall is { } met)
        {
            text.AppendLine(measure.Kind == MeasureKind.Percent
                ? string.Create(CultureInfo.InvariantCulture,
                    $"Persen {condition.Label} of the {total} {Noun(catalog, total)}{matching}: {met.Value}% ({met.Part} of {total} {catalog.Noun}).")
                : string.Create(CultureInfo.InvariantCulture,
                    $"{Capital(condition.Label)}: {met.Part} of the {total} {Noun(catalog, total)}{matching}{Names(catalog, met.Holders, met.Part > 0 && met.Holders.Count <= maxItems)}."));
            return;
        }

        var field = measure.Field!;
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
        var total = result.Total;
        var per = table.Second is { } second ? $"{table.Field.Label} and {second.Label}" : table.Field.Label;
        var explained = new[] { table.Field, table.Second }.OfType<NumberField<T>>().Select(field => field.Explain(context)).OfType<string>().ToList();
        var explain = explained.Count > 0 ? $" ({string.Join("; ", explained)})" : string.Empty;
        var heading = measure.Kind switch
        {
            MeasureKind.Count => $"{GroupHeading(catalog)}{per}{explain}{matching}, {total}{GroupTotal}",
            MeasureKind.CountWhere => $"{Capital(measure.Condition!.Label)} per {per}{explain}{matching}, {total} {catalog.Noun}{GroupTotal}",
            MeasureKind.Percent => $"Persen {measure.Condition!.Label} per {per}{explain}{matching}, {total} {catalog.Noun}{GroupTotal}",
            MeasureKind.Distinct => $"{Capital(catalog.Distinct!.Noun)} per {per}{explain}{matching}, {total} {catalog.Noun}{GroupTotal}",
            MeasureKind.Average => $"Average {measure.Field!.Label} per {per}{explain}{matching}, {total} {Noun(catalog, total)}{GroupTotal}",
            _ => $"{Extreme(measure)} {measure.Field!.Label} per {per}{explain}{matching}, {total} {Noun(catalog, total)}{GroupTotal}",
        };
        text.Append(heading).Append(Sorted(table)).AppendLine(":");

        // Names, or the days that meet a condition, when there are few enough of what is named.
        var named = measure.Kind is MeasureKind.CountWhere or MeasureKind.Distinct ? table.Rows.Sum(row => row.Value?.Part ?? 0) : total;
        var withNames = named <= maxItems;
        var namesLeftOut = false;
        var lines = table.Rows.Where(row => row.Members.Count > 0).ToList();
        foreach (var row in lines.Take(maxItems))
        {
            var (line, usesNames) = GroupLine(catalog, measure, table, row, withNames, context);
            namesLeftOut |= usesNames && !withNames;
            text.AppendLine(CultureInfo.InvariantCulture, $"- {row.Label}: {line}");
        }

        if (lines.Count > maxItems)
        {
            text.AppendLine(CultureInfo.InvariantCulture,
                $"Only the first {maxItems} of {lines.Count} {table.Field.Label} groups are listed{NarrowIt}.");
        }

        // Measured with qwen3:8b: of 12 lines per year of service, mostly 0, it left out the last one. Only groups with
        // someone get a line; the empty ones are said once, and so is the last group. Not when only the first groups
        // asked for are kept: the others are not empty.
        var empty = table.Rows.Where(row => row.Members.Count == 0).Select(row => row.Label).ToList();
        if (empty.Count > 0 && table.SortedHighFirst is null)
        {
            text.AppendLine(CultureInfo.InvariantCulture,
                $"Nobody is in {string.Join(", ", empty)} (0 {catalog.Noun} each). The last {table.Field.Label} group is {table.Rows.Last(row => row.Members.Count > 0).Label}.");
        }

        if (table.NotRecorded.Count > 0)
        {
            namesLeftOut |= !withNames;
            text.AppendLine(CultureInfo.InvariantCulture,
                $"{Capital(table.Field.Label)} not recorded: {Counted(catalog, table.NotRecorded, withNames)} ({table.NotRecordedPercent}%).");
        }

        if (table.Second is { } secondField && table.ColumnsNotRecorded.Count > 0)
        {
            text.AppendLine(CultureInfo.InvariantCulture,
                $"{Capital(secondField.Label)} not recorded: {Counted(catalog, table.ColumnsNotRecorded, withNames)}.");
        }

        if (namesLeftOut)
        {
            text.AppendLine(CultureInfo.InvariantCulture, $"Names are left out: there are more than {maxItems} {catalog.Items.Plural}.");
        }
    }

    /// <summary>". Sorted from the most; only the first 2 of 5 are listed", or nothing when the groups are not sorted by value.</summary>
    private static string Sorted<T>(GroupTable<T> table)
    {
        if (table.SortedHighFirst is not { } highFirst)
        {
            return string.Empty;
        }

        var listed = table.Rows.Count;
        var which = listed == table.GroupCount ? string.Empty
            : listed == 1 ? string.Create(CultureInfo.InvariantCulture, $"; only the first of {table.GroupCount} is listed")
            : string.Create(CultureInfo.InvariantCulture, $"; only the first {listed} of {table.GroupCount} are listed");
        return $". Sorted from the {(highFirst ? "most" : "least")}{which}";
    }

    /// <summary>One group's line after its label, and whether it names (or would name) items.</summary>
    private static (string Line, bool UsesNames) GroupLine<T>(
        FieldCatalog<T> catalog, Measure<T> measure, GroupTable<T> table, GroupRow<T> row, bool withNames, QueryContext context)
    {
        var count = string.Create(CultureInfo.InvariantCulture, $"{row.Count} {catalog.Noun} ({row.Percent}%)");
        switch (measure.Kind)
        {
            case MeasureKind.Percent:
                return (string.Create(CultureInfo.InvariantCulture,
                    $"{row.Value!.Value}% {measure.Condition!.Label} ({row.Value.Part} of {row.Count} {catalog.Noun})"), false);

            case MeasureKind.CountWhere:
                var met = row.Value!;
                var label = $"{catalog.Noun} {measure.Condition!.Label}";
                return (string.Create(CultureInfo.InvariantCulture,
                    $"{met.Part} of {row.Count} {label} ({met.PartPercent}% of all {table.PartTotal} {label}){Names(catalog, met.Holders, withNames && met.Part > 0)}"), met.Part > 0);

            case MeasureKind.Distinct:
                var different = row.Value!;
                return (string.Create(CultureInfo.InvariantCulture,
                    $"{different.Part} {catalog.Distinct!.Noun}{Different(catalog.Distinct, different.Holders, withNames)}"), true);

            case MeasureKind.Average or MeasureKind.Highest or MeasureKind.Lowest:
                var field = measure.Field!;
                return row.Value switch
                {
                    null => ($"{count}, {field.Label} not known", false),
                    { } value when measure.Kind == MeasureKind.Average =>
                        ($"average {field.Label} {field.WithUnit(value.Value)}, {count}{Names(catalog, row.Members, withNames)}", true),
                    { } value => ($"{field.Label} {field.WithUnit(value.Value)}: {string.Join("; ", value.Holders.Select(catalog.Identify))}; {count}", false),
                };
        }

        if (table.Second is not null)
        {
            var split = table.Columns
                .Select((column, index) => (Column: column, Members: row.Split[index]))
                .Where(cell => cell.Members.Count > 0)
                .Select(cell => $"{cell.Column}: {Counted(catalog, cell.Members, withNames)}");
            return ($"{count}; {string.Join("; ", split)}", true);
        }

        return catalog.GroupDetail(table.Field, row.Members, context) switch
        {
            null => ($"{count}{Names(catalog, row.Members, withNames)}", true),
            { Length: 0 } => (count, false),
            var detail => ($"{count}; {detail}", false),
        };
    }

    /// <summary>"2 barang (Kardus, kode B-01; Lakban, kode B-02)", or "2 barang" without names.</summary>
    private static string Counted<T>(FieldCatalog<T> catalog, IReadOnlyList<T> items, bool withNames) =>
        withNames
            ? string.Create(CultureInfo.InvariantCulture, $"{catalog.Weigh(items)} {catalog.Noun} ({string.Join("; ", items.Select(catalog.Identify))})")
            : string.Create(CultureInfo.InvariantCulture, $"{catalog.Weigh(items)} {catalog.Noun}");

    /// <summary>": Budi Santoso (K-001); Siti Aminah (K-002)": the different ones counted, or nothing without names.</summary>
    private static string Different<T>(DistinctCount<T> distinct, IReadOnlyList<T> holders, bool withNames) =>
        withNames && holders.Count > 0 ? $": {string.Join("; ", holders.Select(distinct.Name))}" : string.Empty;

    private static string Names<T>(FieldCatalog<T> catalog, IReadOnlyList<T> items, bool withNames) =>
        withNames ? $": {string.Join("; ", items.Select(catalog.Identify))}" : string.Empty;

    private static string Noun<T>(FieldCatalog<T> catalog, int count) => count == 1 ? catalog.Items.Singular : catalog.Items.Plural;

    private static string Extreme<T>(Measure<T> measure) => measure.Kind == MeasureKind.Highest ? "Highest" : "Lowest";

    private static string Capital(string text) => text.Length == 0 ? text : char.ToUpperInvariant(text[0]) + text[1..];
}
