using System.Text.Json.Serialization;

namespace PrivateAI.SharedKernel.Tables;

/// <summary>What the cells of a column are, so they are written the way the user reads them.</summary>
public enum TableColumnKind
{
    Text,

    /// <summary>A number with a decimal point: "37.8".</summary>
    Number,

    /// <summary>A day, as yyyy-MM-dd.</summary>
    Date,

    /// <summary>A time of day, as HH:mm.</summary>
    Time,

    /// <summary>A day, week, month or year that was counted by, named as in a chart.</summary>
    Moment,
}

/// <param name="Name">The heading, for the user: "Masa kerja".</param>
public sealed record TableColumn(string Name, TableColumnKind Kind)
{
    public string Name { get; } = !string.IsNullOrWhiteSpace(Name)
        ? Name
        : throw new ArgumentException("A column needs a name.", nameof(Name));

    /// <summary>What the numbers are, such as "tahun" or "%"; <c>null</c> when the name says it.</summary>
    public string? Unit { get; init; }
}

/// <summary>
/// The rows of a tool's result as the user is shown them, filled in by code from the data and never by the model. Every cell is text,
/// written the same for every user; <c>null</c> is a value the data does not have.
/// </summary>
/// <param name="TotalRows">How many rows there were; more than <see cref="MaxRows"/> are not all here.</param>
public sealed record DataTable(IReadOnlyList<TableColumn> Columns, IReadOnlyList<IReadOnlyList<string?>> Rows, int TotalRows)
{
    /// <summary>Most rows of a table; who needs more asks a narrower question.</summary>
    public const int MaxRows = 200;

    public IReadOnlyList<TableColumn> Columns { get; } = Columns is { Count: > 0 }
        ? Columns
        : throw new ArgumentException("A table needs at least one column.", nameof(Columns));

    public IReadOnlyList<IReadOnlyList<string?>> Rows { get; } = Rows is not null && Rows.All(row => row.Count == Columns.Count)
        ? Rows
        : throw new ArgumentException("Every row needs exactly one cell per column.", nameof(Rows));

    public int TotalRows { get; } = TotalRows >= Rows.Count
        ? TotalRows
        : throw new ArgumentException("There cannot be fewer rows than the table has.", nameof(TotalRows));

    /// <summary>
    /// Whether it may be saved with a reply: only counts that name nobody. Rows of a system can hold anything about anyone, so they are
    /// asked for again when somebody wants to see them.
    /// </summary>
    [JsonIgnore]
    public bool MayBeSaved { get; init; }

    /// <summary>The rows as lines of text, "Nama: Budi; Umur: 38 tahun", to look for something in what the user is shown.</summary>
    public string Written() => string.Join('\n', Rows.Select(row => string.Join("; ", Columns.Zip(row)
        .Where(cell => cell.Second is not null)
        .Select(cell => $"{cell.First.Name}: {cell.Second}{(cell.First.Unit is { } unit ? $" {unit}" : string.Empty)}"))));

    /// <summary>The first <see cref="MaxRows"/> of the rows.</summary>
    public static DataTable Of(IReadOnlyList<TableColumn> columns, IReadOnlyList<IReadOnlyList<string?>> rows)
    {
        ArgumentNullException.ThrowIfNull(rows);
        return new DataTable(columns, [.. rows.Take(MaxRows)], rows.Count);
    }
}
