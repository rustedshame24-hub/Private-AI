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
    IReadOnlyList<string> Notes);

/// <summary>A filter as the model passed it, read against the data when the query runs.</summary>
internal sealed record FilterText<T>(Field<T> Field, string Text);

/// <summary>Sort by <paramref name="Field"/>, the largest value first when <paramref name="HighFirst"/>.</summary>
internal sealed record SortOrder<T>(Field<T> Field, bool HighFirst);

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
}

/// <summary>What is worked out per group, or for every match without groups.</summary>
/// <param name="Field">The number field averaged or compared; null for a count.</param>
internal sealed record Measure<T>(MeasureKind Kind, NumberField<T>? Field)
{
    public bool IsCount => Kind == MeasureKind.Count;
}
