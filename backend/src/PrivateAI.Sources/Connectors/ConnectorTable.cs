using System.Globalization;
using System.Text.Json;
using PrivateAI.SharedKernel.Tables;
using PrivateAI.Sources.Querying;

namespace PrivateAI.Sources.Connectors;

/// <summary>
/// The table of a remote tool's structured rows: every row as the system gave it, also those the model does not get. Which columns, and
/// what they are called, the connector file says; a value that a word list of the tool knows is written the way the users call it.
/// </summary>
internal static class ConnectorTable
{
    public const string RowsProperty = "rows";

    private static readonly (string Format, TableColumnKind Kind)[] Written =
        [("yyyy-MM-dd", TableColumnKind.Date), ("HH:mm", TableColumnKind.Time), ("yyyy-MM", TableColumnKind.Moment)];

    /// <summary>The table; <c>null</c> when the system gave no rows.</summary>
    /// <param name="structured">The tool's structured result, with its rows in <c>rows</c>.</param>
    /// <param name="group">What the rows are per, as the system calls it; <c>null</c> when they are not counted per something.</param>
    public static DataTable? Of(ConnectorToolSettings settings, JsonElement? structured, string? group)
    {
        ArgumentNullException.ThrowIfNull(settings);

        if (structured is not { ValueKind: JsonValueKind.Object } result || !result.TryGetProperty(RowsProperty, out var list) || list.ValueKind != JsonValueKind.Array)
        {
            return null;
        }

        var rows = list.EnumerateArray().Where(row => row.ValueKind == JsonValueKind.Object).ToList();
        var columns = (settings.Table.Count > 0 ? settings.Table : ByTheirOwnName(rows))
            .Where(column => rows.Exists(row => row.TryGetProperty(column.Column, out _)))
            .ToList();
        if (columns.Count == 0)
        {
            return null;
        }

        var shown = columns.Select(column => Shown(settings, column, rows, group)).ToList();
        return DataTable.Of(
            [.. shown.Select(column => column.Column)],
            [.. rows.Select((_, index) => (IReadOnlyList<string?>)[.. shown.Select(column => column.Cells[index])])])
            with { MayBeSaved = settings.Chart is { } chart && (group is null || !chart.People.Contains(group, StringComparer.OrdinalIgnoreCase)) };
    }

    private static List<ConnectorTableColumn> ByTheirOwnName(List<JsonElement> rows) =>
        [.. rows.SelectMany(row => row.EnumerateObject())
            .Where(property => property.Value.ValueKind is not (JsonValueKind.Object or JsonValueKind.Array))
            .Select(property => property.Name)
            .Distinct(StringComparer.Ordinal)
            .Select(name => new ConnectorTableColumn(name, name))];

    private static (TableColumn Column, List<string?> Cells) Shown(ConnectorToolSettings settings, ConnectorTableColumn column, List<JsonElement> rows, string? group)
    {
        var values = rows.Select(row => row.TryGetProperty(column.Column, out var value) ? value : default).ToList();
        var cells = values.Select(Text).ToList();

        // What the rows are counted by is named by the question, so its column is called that, and has the values of that argument.
        var isGroup = settings.Chart is { By: not null } chart && chart.Label == column.Column && group is not null;
        var words = settings.Words.GetValueOrDefault(isGroup ? group! : column.Column);
        var title = isGroup ? QueryTitle.Capital(settings.Words[settings.Chart!.By!].NameOf(group!)) : column.Title;
        return (new TableColumn(title, KindOf(values, cells)), words is null ? cells : [.. cells.Select(cell => cell is null ? null : Below(title, words.NameOf(cell)))]);
    }

    /// <summary>"Tinggi" of "prioritas tinggi" in the column "Prioritas".</summary>
    private static string Below(string title, string name) => name.StartsWith($"{title} ", StringComparison.OrdinalIgnoreCase) ? name[(title.Length + 1)..] : name;

    private static string? Text(JsonElement value) => value.ValueKind switch
    {
        JsonValueKind.String => string.IsNullOrWhiteSpace(value.GetString()) ? null : value.GetString(),
        JsonValueKind.Number => value.GetRawText(),
        JsonValueKind.True => "Ya",
        JsonValueKind.False => "Tidak",
        _ => null,
    };

    /// <summary>What every value of the column is that has one.</summary>
    private static TableColumnKind KindOf(List<JsonElement> values, List<string?> cells)
    {
        if (values.TrueForAll(value => value.ValueKind is JsonValueKind.Number or JsonValueKind.Null or JsonValueKind.Undefined) && cells.Exists(cell => cell is not null))
        {
            return TableColumnKind.Number;
        }

        var written = cells.OfType<string>().ToList();
        return written.Count == 0
            ? TableColumnKind.Text
            : Written.Where(one => written.TrueForAll(cell => DateTime.TryParseExact(cell, one.Format, CultureInfo.InvariantCulture, DateTimeStyles.None, out _)))
                .Select(one => one.Kind)
                .FirstOrDefault(TableColumnKind.Text);
    }
}
