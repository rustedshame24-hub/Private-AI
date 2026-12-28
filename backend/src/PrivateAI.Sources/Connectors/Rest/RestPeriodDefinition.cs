namespace PrivateAI.Sources.Connectors.Rest;

/// <summary>
/// How a list is asked for by period: one call per calendar month, kept for the day like any other list. For what a system
/// writes down every day, which is too much to fetch as a whole.
/// </summary>
/// <param name="Column">The column with the day, or the month, a row is about.</param>
/// <param name="FromParameter">The parameter that takes the month's first day, as yyyy-MM-dd.</param>
/// <param name="ToParameter">The parameter that takes its last day.</param>
/// <param name="SkipsFetchDay">
/// Whether rows of the day they were fetched on, and later, are left out: that day is not over, so they are not complete.
/// </param>
public sealed record RestPeriod(string Column, string FromParameter, string ToParameter, bool SkipsFetchDay);

/// <summary>The period every question has, as two arguments of the tools.</summary>
/// <param name="Field">The field with the day of a row.</param>
/// <param name="From">The argument with the first day, such as "dari".</param>
/// <param name="To">The argument with the last day, such as "sampai".</param>
/// <param name="MaxMonths">The most calendar months one question may cover.</param>
public sealed record RestAskedPeriod(string Field, string From, string To, int MaxMonths);

/// <summary>Another list with details of what a row is about; only fetched for a question that uses one of them.</summary>
/// <param name="On">The column both lists have, which says which row belongs to which.</param>
public sealed record RestJoin(string Data, string On);

/// <summary>
/// The system's own counts, for periods whose rows are too many to fetch for one question. Only what they are counted by can
/// be asked of them.
/// </summary>
/// <param name="FromMonths">Periods of this many calendar months or more are answered from the counts.</param>
/// <param name="CountedFrom">Where the numbers are from, in English: "orders per month, shelf and status".</param>
/// <param name="OnlyCounts">What there is and nothing else, with the fields as the user knows them: "the orders per bulan, rak and status".</param>
/// <param name="Catalog">The counts as rows of their own, each worth its <see cref="RestCatalog.Weight"/>.</param>
public sealed record RestRollup(int FromMonths, string CountedFrom, string OnlyCounts, RestCatalog Catalog);
