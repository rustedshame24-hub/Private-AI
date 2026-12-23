namespace PrivateAI.Application.Querying;

/// <summary>
/// Something that can be counted within each group, or as a share of it: "terlambat", "hadir", "laris". It is a filter
/// on one field (<paramref name="Field"/> = <paramref name="Value"/>), so the field's own reading of values applies.
/// "jumlah terlambat per dept" counts it in every department, also where it is zero, which filtering first would lose.
/// </summary>
/// <param name="Label">How it is written for the model and in chart titles: "terlambat".</param>
/// <param name="Words">What a question or a model calls it ("telat"); the label counts too.</param>
internal sealed record Condition<T>(string Label, IReadOnlyList<string> Words, Field<T> Field, string Value)
{
    /// <summary>The label and the words, as <see cref="QueryText.Words"/>.</summary>
    public IReadOnlyList<string> AllWords { get; } = [.. new[] { Label }.Concat(Words).Select(QueryText.Words).Distinct(StringComparer.Ordinal)];
}
