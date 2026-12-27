namespace PrivateAI.Sources.Connectors.Rest;

/// <summary>
/// Something that can be asked about a row. Its kind says how it is worked out and read; there are no formulas in a file.
/// A question no kind can answer needs a new kind here, named after what it does and not after the system that needs it.
/// </summary>
public abstract record RestField
{
    /// <summary>The argument the model fills in, such as "tanggal_beli".</summary>
    public required string Name { get; init; }

    /// <summary>How it is named in the data's lines.</summary>
    public required string Label { get; init; }

    /// <summary>The column it reads.</summary>
    public required string Column { get; init; }

    /// <summary>Other words for it, as users and models write them.</summary>
    public required IReadOnlyList<string> Words { get; init; }

    /// <summary>What the model is told about the argument; <c>null</c> when it is understood but not offered.</summary>
    public required string? Description { get; init; }
}

/// <summary>Free text, found by a part of it.</summary>
public sealed record RestTextField : RestField
{
    /// <summary>The column a value with a digit is compared with, as a whole; <c>null</c> to look in the text only.</summary>
    public string? CodeColumn { get; init; }

    /// <summary>One argument may hold several values, "A, B"; not for text that has commas of its own.</summary>
    public bool Several { get; init; }

    /// <summary>A value without a digit that has any of these words asks for nothing.</summary>
    public IReadOnlyList<string> IgnoresAny { get; init; } = [];

    /// <summary>A value with only these words asks for nothing.</summary>
    public IReadOnlyList<string> IgnoresOnly { get; init; } = [];
}

/// <summary>One of a few values; rows can be counted per value.</summary>
public sealed record RestCategoryField : RestField
{
    /// <summary>Values that come first, in this order; the others follow by name.</summary>
    public IReadOnlyList<string> Ladder { get; init; } = [];

    /// <summary>A word users write before a value, such as "rak" in "rak A".</summary>
    public string? DropsPrefix { get; init; }
}

/// <summary>A date, asked for by period.</summary>
public sealed record RestDateField : RestField;

/// <summary>Whole years from a date until today; rows can be counted per group of years.</summary>
public sealed record RestYearsSinceField : RestField
{
    /// <summary>Written after the number: "tahun".</summary>
    public required string Unit { get; init; }

    public int GroupSize { get; init; } = 1;

    /// <summary>The first group, also when no row is in it; <c>null</c> to start at the smallest value.</summary>
    public int? FirstGroup { get; init; }

    /// <summary>How the number is worked out, said with counts per group; may name {today}.</summary>
    public TextTemplate? Explain { get; init; }

    /// <summary>Words for the most and the least that mean this field when no field is named: "tertua".</summary>
    public IReadOnlyList<string> Superlatives { get; init; } = [];
}

/// <summary>The year of a date; rows can be counted per year.</summary>
public sealed record RestYearOfField : RestField;

/// <summary>The yearly return of a date, asked for by period.</summary>
public sealed record RestAnniversaryField : RestField
{
    /// <summary>How the n-th return is written; names {years}.</summary>
    public required TextTemplate Turns { get; init; }
}
