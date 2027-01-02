using PrivateAI.SharedKernel.Charts;
using PrivateAI.SharedKernel.Tables;
using PrivateAI.SharedKernel.Tools;

namespace PrivateAI.Chat.Domain;

/// <summary>
/// A tool the model used while writing a reply, for example a lookup of orders in the warehouse system.
/// Stored with the reply so the user can see where its facts came from. The tool's full result is not kept:
/// it may hold personal data, and can be asked for again.
/// </summary>
/// <param name="Name">The tool, for example "data_pesanan".</param>
/// <param name="Arguments">What the model asked for, as text (for example barang = "B-01").</param>
/// <param name="Succeeded">False when the arguments were wrong or the data source failed.</param>
/// <param name="RecordCount">How many records the tool found.</param>
/// <param name="Chart">The chart the tool drew from its data (counts only), or <c>null</c> when it drew none.</param>
public sealed record MessageToolCall(
    string Name, IReadOnlyDictionary<string, string> Arguments, bool Succeeded, int RecordCount, MessageChart? Chart = null)
{
    public string Name { get; } = !string.IsNullOrWhiteSpace(Name)
        ? Name
        : throw new ArgumentException("A tool call needs the tool's name.", nameof(Name));

    public IReadOnlyDictionary<string, string> Arguments { get; } = Arguments
        ?? throw new ArgumentNullException(nameof(Arguments));

    public int RecordCount { get; } = RecordCount >= 0
        ? RecordCount
        : throw new ArgumentOutOfRangeException(nameof(RecordCount), RecordCount, "A record count cannot be negative.");

    /// <summary>The number it came down to; <c>null</c> when that was not exactly one, and for replies from before it was kept.</summary>
    public KeyNumber? KeyNumber { get; init; }

    /// <summary>The table of what was counted; <c>null</c> without one, and for a table that is not saved (<see cref="DataTable.MayBeSaved"/>).</summary>
    public DataTable? Table { get; init; }

    /// <summary>Whether the user was shown a table of it, saved or not; <c>null</c> for replies from before there were tables.</summary>
    public bool? HadTable { get; init; }

    /// <summary>The same with the table the user is shown. Its rows are only kept when they may be saved.</summary>
    public MessageToolCall Showing(DataTable table)
    {
        ArgumentNullException.ThrowIfNull(table);
        return this with { HadTable = true, Table = table.MayBeSaved ? table : null };
    }

    /// <summary>Whether another call asked the same tool for the same.</summary>
    public bool AsksTheSameAs(MessageToolCall other)
    {
        ArgumentNullException.ThrowIfNull(other);
        return Name == other.Name
            && Arguments.Count == other.Arguments.Count
            && Arguments.All(argument => other.Arguments.TryGetValue(argument.Key, out var value) && value == argument.Value);
    }
}
