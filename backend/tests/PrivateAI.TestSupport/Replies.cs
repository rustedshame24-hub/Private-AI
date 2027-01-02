using System.Text.Json;

namespace PrivateAI.TestSupport;

/// <summary>Reads a reply as the user sees it: its text, and the tables of what was looked up for it.</summary>
public static class Replies
{
    /// <param name="message">The data of a "done" event.</param>
    /// <returns>The text, and below it a line per row: "Nama: Budi; Umur: 38 tahun".</returns>
    public static string Shown(JsonElement message) => string.Join('\n', [message.GetProperty("content").GetString()!, .. Rows(message)]);

    private static IEnumerable<string> Rows(JsonElement message) =>
        message.GetProperty("toolCalls") is { ValueKind: JsonValueKind.Array } calls
            ? calls.EnumerateArray().Select(call => call.GetProperty("table")).Where(table => table.ValueKind == JsonValueKind.Object).SelectMany(WrittenRows)
            : [];

    private static IEnumerable<string> WrittenRows(JsonElement table)
    {
        var columns = table.GetProperty("columns").EnumerateArray().Select(column => (Name: column.GetProperty("name").GetString(), Unit: column.GetProperty("unit").GetString())).ToList();
        return table.GetProperty("rows").EnumerateArray().Select(row => string.Join("; ", row.EnumerateArray()
            .Select((cell, index) => cell.GetString() is { } value ? $"{columns[index].Name}: {value} {columns[index].Unit}".TrimEnd() : null)
            .OfType<string>()));
    }
}
