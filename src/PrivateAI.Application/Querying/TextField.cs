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
internal sealed class TextField<T>(
    string name,
    string label,
    IReadOnlyList<string> synonyms,
    Func<T, string?> value,
    Func<T, string, bool>? matches = null,
    bool splitValues = false,
    Func<string, bool>? ignores = null)
    : Field<T>(name, label, synonyms)
{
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

    private bool Matches(T item, string asked) =>
        matches is not null ? matches(item, asked) : value(item) is { } text && QueryText.Holds(text, asked);
}
