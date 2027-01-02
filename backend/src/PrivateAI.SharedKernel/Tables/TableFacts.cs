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

    /// <summary>One line in English: "Counted over all 84 rows: Status: Hadir 79, Sakit 3, Cuti 2; Tanggal: 2026-12-01 to 2026-12-18."</summary>
    /// <returns><c>null</c> when there is nothing to count, or when the table does not have every row.</returns>
    public static string? Of(DataTable table)
    {
        ArgumentNullException.ThrowIfNull(table);

        if (table.Rows.Count < table.TotalRows || table.Rows.Count < 2)
        {
            return null;
        }

        var facts = table.Columns.Select((column, index) => Of(column, [.. table.Rows.Select(row => row[index])])).OfType<string>().ToList();
        return facts.Count == 0 ? null : string.Create(CultureInfo.InvariantCulture, $"Counted over all {table.Rows.Count} rows: {string.Join("; ", facts)}.");
    }

    private static string? Of(TableColumn column, List<string?> cells)
    {
        var values = cells.OfType<string>().ToList();
        switch (column.Kind)
        {
            case TableColumnKind.Text:
                var groups = values.GroupBy(value => value, StringComparer.Ordinal).OrderByDescending(group => group.Count()).ToList();
                return groups.Count is > 0 and <= MostValues && groups.Count < values.Count
                    ? $"{column.Name}: {string.Join(", ", groups.Select(group => string.Create(CultureInfo.InvariantCulture, $"{group.Key} {group.Count()}")))}"
                    : null;

            case TableColumnKind.Date:
                return values.Distinct(StringComparer.Ordinal).Count() > 1 ? $"{column.Name}: {values.Min(StringComparer.Ordinal)} to {values.Max(StringComparer.Ordinal)}" : null;

            default:
                // A value only some rows have marks them, such as how late somebody was.
                return values.Count > 0 && values.Count < cells.Count
                    ? string.Create(CultureInfo.InvariantCulture, $"{column.Name}: {values.Count} rows have one")
                    : null;
        }
    }
}
