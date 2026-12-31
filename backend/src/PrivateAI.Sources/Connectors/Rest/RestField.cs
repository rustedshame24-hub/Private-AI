using PrivateAI.SharedKernel.Prompts;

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

    /// <summary>The joined list its column is in; <c>null</c> for the rows themselves.</summary>
    public string? From { get; init; }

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

    /// <summary>How a group is written when rows are counted per <see cref="CodeColumn"/>; <c>null</c> when they cannot be.</summary>
    public TextTemplate? GroupLabel { get; init; }
}

/// <summary>One of a few values; rows can be counted per value.</summary>
public sealed record RestCategoryField : RestField
{
    /// <summary>Values that come first, in this order; the others follow by name.</summary>
    public IReadOnlyList<string> Ladder { get; init; } = [];

    /// <summary>Words users write before a value, such as "rak" in "rak A" and "yang" in "yang tertunda".</summary>
    public IReadOnlyList<string> DropsPrefix { get; init; } = [];

    /// <summary>Other words for one or several values: "belum selesai".</summary>
    public IReadOnlyDictionary<string, IReadOnlyList<string>> Aliases { get; init; } = new Dictionary<string, IReadOnlyList<string>>();

    /// <summary>Words that stand for every value, so they ask for nothing: "semua status".</summary>
    public IReadOnlyList<string> EveryValue { get; init; } = [];

    /// <summary>The values the column can only have. One of these is understood also when no row has it now.</summary>
    public IReadOnlyList<string> KnownValues { get; init; } = [];
}

/// <summary>A date, asked for by period.</summary>
public sealed record RestDateField : RestField
{
    /// <summary>Whether rows can be counted per day; not for a date that nearly every row has another one of.</summary>
    public bool PerDay { get; init; }
}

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

/// <summary>Whether a time of day is later than a limit, exactly the limit not being later; "ya" or "tidak".</summary>
public sealed record RestAfterField : RestField
{
    public required TimeOnly Limit { get; init; }

    /// <summary>The rows it says something about; <c>null</c> for every row with a time.</summary>
    public RestOnlyWhere? OnlyWhere { get; init; }
}

/// <summary>Whether a column has no value; "ya" or "tidak".</summary>
public sealed record RestMissingField : RestField
{
    /// <summary>The rows that should have a value; <c>null</c> for every row.</summary>
    public RestOnlyWhere? OnlyWhere { get; init; }
}

/// <summary>One column with one value: enough to say which rows a yes-or-no field is about, and no more than that.</summary>
public sealed record RestOnlyWhere(string Column, string Value);

/// <summary>A time of day: compared, averaged and written as "07:58".</summary>
public sealed record RestTimeOfDayField : RestField;

/// <summary>How many minutes a time is past the limit of a <see cref="RestAfterField"/>.</summary>
public sealed record RestMinutesPastField : RestField
{
    public required RestAfterField After { get; init; }

    /// <summary>Written after the number: "menit".</summary>
    public required string Unit { get; init; }
}

/// <summary>The day of the week of a date; rows can be counted per day of the week.</summary>
public sealed record RestWeekdayField : RestField
{
    /// <summary>The names of the seven days, Monday first.</summary>
    public required IReadOnlyList<string> Names { get; init; }
}

/// <summary>The week of a date, Monday to Sunday; rows can be counted per week.</summary>
public sealed record RestWeekOfField : RestField;

/// <summary>The calendar month of a date, written as yyyy-MM; rows can be counted per month.</summary>
public sealed record RestMonthOfField : RestField;
