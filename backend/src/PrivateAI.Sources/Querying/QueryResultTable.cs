using System.Globalization;
using PrivateAI.SharedKernel.Tables;

namespace PrivateAI.Sources.Querying;

/// <summary>
/// The table of a <see cref="QueryResult{T}"/>: a row per item with the catalog's columns, or a row per group with what was counted or
/// worked out for it. The model never fills it in, and it has every row, also those the model does not get.
/// </summary>
internal static class QueryResultTable
{
    private const string Count = "Jumlah";
    private const string Share = "Persen";
    private const string From = "Dari";
    private const string Note = "Keterangan";
    private const string NotRecorded = "Tidak tercatat";
    private const string Percent = "%";

    /// <summary>The table; <c>null</c> when nothing was found, or when it all comes down to one number.</summary>
    public static DataTable? Build<T>(FieldCatalog<T> catalog, QueryResult<T> result, QueryContext context)
    {
        ArgumentNullException.ThrowIfNull(catalog);
        ArgumentNullException.ThrowIfNull(result);

        return result.Matches.Count == 0 ? null
            : result.Groups is { } groups ? OfGroups(catalog, result.Spec.Measure, groups)
            : result.Spec.Measure.IsCount && catalog.Columns.Count > 0 ? OfItems(catalog, result, context)
            : null;
    }

    private static DataTable OfItems<T>(FieldCatalog<T> catalog, QueryResult<T> result, QueryContext context)
    {
        var notes = result.Rows.Select(item => string.Join("; ", result.Annotations.Select(annotate => annotate(item)).OfType<string>())).ToList();
        var hasNotes = notes.Exists(note => note.Length > 0);
        return DataTable.Of(
            [.. catalog.Columns.Select(column => column.Column), .. hasNotes ? [new TableColumn(Note, TableColumnKind.Text)] : (TableColumn[])[]],
            [.. result.Rows.Select((item, index) => (IReadOnlyList<string?>)
                [.. catalog.Columns.Select(column => column.Cell(item, context)), .. hasNotes ? [notes[index]] : (string?[])[]])]);
    }

    private static DataTable OfGroups<T>(FieldCatalog<T> catalog, Measure<T> measure, GroupTable<T> table)
    {
        var group = new TableColumn(QueryTitle.Capital(table.Field.Label), table.Field.IsOverTime ? TableColumnKind.Moment : TableColumnKind.Text);
        var (columns, cells) = measure.IsCount
            ? table.Second is null ? Counted(catalog) : Split(catalog, table)
            : WorkedOut(catalog, measure);

        // As in the chart: a count is also given for the groups between others that have nobody, and something else only where there is something.
        var rows = table.Rows.Where(row => measure.IsCount ? table.Second is null || row.Members.Count > 0 : row.Members.Count > 0)
            .Select(row => (IReadOnlyList<string?>)[row.Label, .. cells(row)])
            .ToList();
        if (measure.IsCount && table.NotRecorded.Count > 0)
        {
            string?[] total = [Written(catalog.Weigh(table.NotRecorded)), .. table.Second is null ? [Written(table.NotRecordedPercent)] : (string?[])[]];
            rows.Add([NotRecorded, .. Enumerable.Repeat<string?>(null, columns.Count - total.Length), .. total]);
        }

        return DataTable.Of([group, .. columns], rows) with { MayBeSaved = NamesNobody(catalog, measure, table) };
    }

    private static (IReadOnlyList<TableColumn> Columns, Func<GroupRow<T>, IEnumerable<string?>> Cells) Counted<T>(FieldCatalog<T> catalog) =>
        ([Number(Count, catalog.Noun), Number(Share, Percent)], row => [Written(row.Count), Written(row.Percent)]);

    private static (IReadOnlyList<TableColumn> Columns, Func<GroupRow<T>, IEnumerable<string?>> Cells) Split<T>(FieldCatalog<T> catalog, GroupTable<T> table)
    {
        // What has no value for the second field is in the total, so without a column of its own the numbers would not add up.
        var hasRest = table.Rows.Any(row => Rest(row) > 0);
        return (
            [.. table.Columns.Select(column => Number(column, unit: null)), .. hasRest ? [Number(NotRecorded, unit: null)] : (TableColumn[])[], Number(Count, catalog.Noun)],
            row => [.. row.Split.Select(members => Written(catalog.Weigh(members))), .. hasRest ? [Written(Rest(row))] : (string?[])[], Written(row.Count)]);

        int Rest(GroupRow<T> row) => row.Count - row.Split.Sum(catalog.Weigh);
    }

    private static (IReadOnlyList<TableColumn> Columns, Func<GroupRow<T>, IEnumerable<string?>> Cells) WorkedOut<T>(FieldCatalog<T> catalog, Measure<T> measure)
    {
        var name = QueryTitle.Of(catalog, measure);
        var from = Number(From, catalog.Noun);
        switch (measure.Kind)
        {
            case MeasureKind.CountWhere:
                return ([Number(name, catalog.Noun), from], row => [Written(row.Value!.Part), Written(row.Count)]);

            case MeasureKind.Percent:
                return (
                    [Number(name, Percent), Number(QueryTitle.Capital(measure.Condition!.Label), catalog.Noun), from],
                    row => [Written(row.Value!.Value), Written(row.Value.Part), Written(row.Count)]);

            case MeasureKind.Distinct:
                return ([Number(name, unit: null), from], row => [Written(row.Value!.Part), Written(row.Count)]);
        }

        var field = measure.Field!;
        var value = field.IsTimeOfDay ? new TableColumn(name, TableColumnKind.Time) : Number(name, field.Unit);
        return measure.Kind == MeasureKind.Average
            ? ([value, from], row => [Worked(row), Written(row.Count)])
            : ([value, new TableColumn(QueryTitle.Capital(catalog.ItemField?.Label ?? catalog.Noun), TableColumnKind.Text)],
                row => [Worked(row), row.Value is { } worked ? string.Join("; ", worked.Holders.Select(catalog.Identify)) : null]);

        string? Worked(GroupRow<T> row) => row.Value is not { } worked ? null : field.IsTimeOfDay ? field.WithUnit(worked.Value) : Written(worked.Value);
    }

    /// <summary>Not when a row is about one of the items, such as a person, or names the one with the largest value.</summary>
    private static bool NamesNobody<T>(FieldCatalog<T> catalog, Measure<T> measure, GroupTable<T> table) =>
        measure.Kind is not (MeasureKind.Highest or MeasureKind.Lowest)
        && (catalog.ItemField is not { } item || (table.Field != item && table.Second != item));

    private static TableColumn Number(string name, string? unit) =>
        new(name, TableColumnKind.Number) { Unit = string.IsNullOrEmpty(unit) || name.EndsWith(unit, StringComparison.OrdinalIgnoreCase) ? null : unit };

    private static string Written(double number) => number.ToString("0.#", CultureInfo.InvariantCulture);
}
