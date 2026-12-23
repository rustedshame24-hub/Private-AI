using PrivateAI.Domain.Conversations;

namespace PrivateAI.Application.Querying;

/// <summary>
/// One question as the engine runs it: which items (filters, all must match), in which order and how many, or counted
/// per one or two fields, and what is worked out per group.
/// </summary>
/// <param name="Limit">Only this many items, the first after sorting (ties with the last are kept); null for all.</param>
/// <param name="GroupBy">Zero, one or two fields to count per; none lists the items.</param>
/// <param name="Chart">The chart asked for; null for none.</param>
/// <param name="Notes">Facts for the model from reading the arguments, for example an argument that was ignored.</param>
internal sealed record QuerySpec<T>(
    IReadOnlyList<FilterText<T>> Filters,
    SortOrder<T>? Sort,
    int? Limit,
    IReadOnlyList<Field<T>> GroupBy,
    Measure<T> Measure,
    ChartKind? Chart,
    IReadOnlyList<string> Notes)
{
    /// <summary>Why the chart is not drawn quite as asked (a pie per status instead of per employee), said with the chart.</summary>
    public IReadOnlyList<string> ChartNotes { get; init; } = [];
}

/// <summary>A filter as the model passed it, read against the data when the query runs.</summary>
internal sealed record FilterText<T>(Field<T> Field, string Text);

/// <summary>
/// Sort by <paramref name="Field"/>, the largest value first when <paramref name="HighFirst"/>. Without a field, groups
/// are sorted by what was counted or worked out for them ("siapa yang paling sering terlambat").
/// </summary>
internal sealed record SortOrder<T>(Field<T>? Field, bool HighFirst);

internal enum MeasureKind
{
    /// <summary>How many items (the default).</summary>
    Count,

    /// <summary>The average of a number field.</summary>
    Average,

    /// <summary>The item or items with the largest value of a number field.</summary>
    Highest,

    /// <summary>The item or items with the smallest value of a number field.</summary>
    Lowest,

    /// <summary>How many items meet a <see cref="Condition{T}"/> ("jumlah terlambat"), also where none does.</summary>
    CountWhere,

    /// <summary>The share, in whole percents, of the items that meet a <see cref="Condition{T}"/> ("persen hadir").</summary>
    Percent,

    /// <summary>How many different ones there are among the items (<see cref="FieldCatalog{T}.Distinct"/>: the employees among attendance days).</summary>
    Distinct,
}

/// <summary>What is worked out per group, or for every match without groups.</summary>
/// <param name="Field">The number field averaged or compared; null otherwise.</param>
/// <param name="Condition">What is counted or shared for <see cref="MeasureKind.CountWhere"/> and <see cref="MeasureKind.Percent"/>.</param>
internal sealed record Measure<T>(MeasureKind Kind, NumberField<T>? Field, Condition<T>? Condition = null)
{
    public bool IsCount => Kind == MeasureKind.Count;

    /// <summary>True for a count of something: items, items meeting a condition, or different ones among them.</summary>
    public bool CountsSomething => Kind is MeasureKind.Count or MeasureKind.CountWhere or MeasureKind.Distinct;

    /// <summary>True for an average, highest or lowest value of <see cref="Field"/>.</summary>
    public bool IsNumber => Kind is MeasureKind.Average or MeasureKind.Highest or MeasureKind.Lowest;
}
