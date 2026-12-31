using PrivateAI.SharedKernel.Prompts;

namespace PrivateAI.Sources.Connectors.Rest;

/// <summary>What can be counted in every group, or as a share of it: "jumlah terlambat", "persen selesai".</summary>
/// <param name="Label">How it is written for the model and in chart titles.</param>
/// <param name="Value">What the field is filtered on.</param>
/// <param name="Words">Other words for it.</param>
public sealed record RestCondition(string Label, string Field, string Value, IReadOnlyList<string> Words);

/// <summary>What "how many" can also mean when a row is not one of them: the goods among the orders.</summary>
/// <param name="Noun">What is counted: "barang".</param>
/// <param name="Column">Which one a row is about.</param>
/// <param name="Name">How one is named.</param>
/// <param name="Words">What a question calls the count: "berapa barang".</param>
/// <param name="PerDayWhenNarrowed">
/// Whether a count per day of only some rows counts these and not the rows: "berapa yang tertunda tiap hari".
/// </param>
public sealed record RestDistinct(string Noun, string Column, TextTemplate Name, IReadOnlyList<string> Words, bool PerDayWhenNarrowed);

/// <summary>Which charts say something about these rows.</summary>
/// <param name="SplitBy">
/// The field a chart of all rows is split by: bars get a part per value, and a pie per another field is drawn per this one.
/// </param>
/// <param name="SplitNote">Said to the model when a pie was drawn per <paramref name="SplitBy"/> instead of as asked.</param>
/// <param name="NarrowedBy">A filter on one of these asks for only some rows; a chart of those is drawn as asked.</param>
/// <param name="FoldsSmallSlices">Whether the smallest slices of a pie become one, instead of drawing bars.</param>
public sealed record RestCharts(
    string? SplitBy, string? SplitNote, IReadOnlyList<string> NarrowedBy, bool FoldsSmallSlices, RestPieShows? PieShows);

/// <summary>A pie of all rows per one field that counts only some of them, as all of them would only show how large each slice's group is.</summary>
/// <param name="Per">The field of the pie.</param>
/// <param name="Counts">The label of the condition that is counted.</param>
/// <param name="Note">Said to the model with the chart.</param>
public sealed record RestPieShows(string Per, string Counts, string Note);

/// <summary>One part of what is written after a group's count.</summary>
/// <param name="Condition">The label of the condition that is counted.</param>
/// <param name="Lists">Whether the rows are named as well, when there are few.</param>
/// <param name="With">The field whose value is written with each.</param>
public sealed record RestGroupDetail(string Condition, bool Lists, string? With);
