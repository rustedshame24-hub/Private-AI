namespace PrivateAI.Application.Querying;

/// <summary>
/// A field of free text (nama, lulusan, alamat): a filter keeps the items whose text holds what was asked, letter case,
/// spaces and punctuation aside, or whose words have it as initials ("ITB"). "bukan …" keeps the others, "kosong" the
/// items without text.
/// </summary>
/// <param name="matches">
/// How an item matches one asked value, instead of <see cref="QueryText.Holds"/>; for example an employee number
/// matched exactly, a name in part.
/// </param>
/// <param name="splitValues">True when one argument may hold several values ("Budi, Siti"); not for addresses, which hold commas.</param>
/// <param name="ignores">True for a value that asks for nothing (see <see cref="Field{T}.Ignores"/>).</param>
/// <param name="groupKey">
/// What items are counted per, when they can be (the employee number of an attendance day: two employees may share a
/// name); null when free text makes no groups.
/// </param>
/// <param name="groupLabel">How a group is written: "Budi Santoso (K-001)".</param>
internal sealed class TextField<T>(
    string name,
    string label,
    IReadOnlyList<string> synonyms,
    Func<T, string?> value,
    Func<T, string, bool>? matches = null,
    bool splitValues = false,
    Func<string, bool>? ignores = null,
    Func<T, string?>? groupKey = null,
    Func<T, string>? groupLabel = null)
    : Field<T>(name, label, synonyms)
{
    public override bool CanGroup => groupKey is not null;

    public override bool Ignores(string text) => ignores?.Invoke(text) ?? false;

    public override FieldFilter<T> Filter(string text, IReadOnlyList<T> items, QueryContext context)
    {
        var (asked, negated) = QueryText.WithoutNot(text);
        if (QueryText.AsksForEmpty(asked))
        {
            return negated
                ? new FieldFilter<T>(item => !string.IsNullOrWhiteSpace(value(item)), $"{Label} recorded")
                : new FieldFilter<T>(item => string.IsNullOrWhiteSpace(value(item)), $"{Label} not recorded");
        }

        IReadOnlyList<string> values = splitValues ? QueryText.Values(asked) : [asked];
        var description = $"{Label} {(negated ? "not " : string.Empty)}{QueryText.Either([.. values.Select(one => $"'{one}'")])}";
        return new FieldFilter<T>(item => values.Any(one => Matches(item, one)) != negated, description);
    }

    public override IComparable? SortKey(T item, QueryContext context) => value(item)?.Trim().ToUpperInvariant();

    /// <summary>One group per key, in key order; items without a key are not recorded.</summary>
    public override Buckets<T> Group(IReadOnlyList<T> items, QueryContext context)
    {
        if (groupKey is null)
        {
            return base.Group(items, context);
        }

        var keyed = items.Select(item => (Item: item, Key: groupKey(item))).ToList();
        var groups = keyed.Where(pair => pair.Key is not null)
            .GroupBy(pair => pair.Key!, StringComparer.Ordinal)
            .OrderBy(group => group.Key, StringComparer.Ordinal)
            .Select(group => new Bucket<T>(
                groupLabel is null ? group.Key : groupLabel(group.First().Item),
                [.. group.Select(pair => pair.Item)]))
            .ToList();
        return new Buckets<T>(groups, [.. keyed.Where(pair => pair.Key is null).Select(pair => pair.Item)]);
    }

    private bool Matches(T item, string asked) =>
        matches is not null ? matches(item, asked) : value(item) is { } text && QueryText.Holds(text, asked);
}
