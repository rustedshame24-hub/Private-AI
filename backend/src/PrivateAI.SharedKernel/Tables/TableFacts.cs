using System.Globalization;

namespace PrivateAI.SharedKernel.Tables;

/// <summary>
/// What the rows of a table come down to, for the model to sum it up with. It gets only the first rows of a long table and counts
/// badly, so the code counts over every row.
/// </summary>
public static class TableFacts
{
    // More different values than this say nothing at a glance.
    private const int MostValues = 6;

    // Measured: asked for "stok semua suku cadang", both models added the stock of all parts up, and wrongly.
    private const string NoTotals = "Nothing was added up: a total that is not in the data is not known.";

    /// <summary>One line in English: "Counted over all 84 rows: Status: Hadir in 79 rows, Sakit in 3, Cuti in 2; Masuk: 07:40 to 08:40."</summary>
    /// <returns><c>null</c> when there is nothing to count, or when the table does not have every row.</returns>
    public static string? Of(DataTable table)
    {
        ArgumentNullException.ThrowIfNull(table);

        if (table.Rows.Count < table.TotalRows || table.Rows.Count < 2)
        {
            return null;
        }

        var facts = table.Columns.Select((column, index) => Of(column, [.. table.Rows.Select(row => row[index])])).OfType<string>().ToList();
        return facts.Count == 0 ? null : string.Create(CultureInfo.InvariantCulture, $"Counted over all {table.Rows.Count} rows: {string.Join("; ", facts)}. {NoTotals}");
    }

    private static string? Of(TableColumn column, List<string?> cells)
    {
        var values = cells.OfType<string>().ToList();
        switch (column.Kind)
        {
            case TableColumnKind.Text:
                var groups = values.GroupBy(value => value, StringComparer.Ordinal).OrderByDescending(group => group.Count()).ToList();
                return groups.Count is > 0 and <= MostValues && groups.Count < values.Count
                    ? $"{column.Name}: {string.Join(", ", groups.Select((group, place) => string.Create(CultureInfo.InvariantCulture, $"{group.Key} in {group.Count()}{(place == 0 ? " rows" : string.Empty)}")))}"
                    : null;

            case TableColumnKind.Moment:
                return null; // what the rows are per

            default:
                // A value only some rows have marks them, such as how late somebody was.
                var marked = values.Count > 0 && values.Count < cells.Count ? string.Create(CultureInfo.InvariantCulture, $"in {values.Count} rows") : null;
                var range = values.Distinct(StringComparer.Ordinal).Count() > 1 ? Range(column.Kind, values) : null;
                return marked is null && range is null ? null : $"{column.Name}: {string.Join(", ", new[] { marked, range }.OfType<string>())}";
        }
    }

    /// <summary>"0 to 60"; <c>null</c> when a value is not what its column says.</summary>
    private static string? Range(TableColumnKind kind, List<string> values)
    {
        if (kind != TableColumnKind.Number)
        {
            return $"{values.Min(StringComparer.Ordinal)} to {values.Max(StringComparer.Ordinal)}"; // 2026-12-02 and 07:40 sort as they are
        }

        var numbers = values.Select(value => decimal.TryParse(value, NumberStyles.Number, CultureInfo.InvariantCulture, out var number) ? number : (decimal?)null).ToList();
        return numbers.Contains(null) ? null : string.Create(CultureInfo.InvariantCulture, $"{numbers.Min()} to {numbers.Max()}");
    }
}
