namespace PrivateAI.Application.Querying;

/// <summary>
/// A yes-or-no field, often worked out by the code (terlambat, tanpa absen pulang). A filter is "ya" or "tidak", or the
/// field's own name ("terlambat", "tidak terlambat"): small models fill the argument with the word the user wrote.
/// </summary>
/// <param name="value">The item's value; null when it does not apply (no clock-in on a sick day), which neither matches.</param>
internal sealed class FlagField<T>(string name, string label, IReadOnlyList<string> synonyms, Func<T, QueryContext, bool?> value)
    : Field<T>(name, label, synonyms)
{
    private static readonly HashSet<string> Yes = new(StringComparer.Ordinal) { "ya", "iya", "y", "yes", "true", "benar", "1" };

    private static readonly HashSet<string> No =
        new(StringComparer.Ordinal) { "tidak", "tdk", "bukan", "enggak", "nggak", "n", "no", "false", "salah", "0" };

    public bool? ValueOf(T item, QueryContext context) => value(item, context);

    public override FieldFilter<T> Filter(string text, IReadOnlyList<T> items, QueryContext context)
    {
        if (Read(text) is not { } wanted)
        {
            return FieldFilters.Invalid<T>($"'{Name}' must be ya or tidak (got '{text}').");
        }

        return new FieldFilter<T>(item => value(item, context) == wanted, wanted ? Label : $"not {Label}");
    }

    public override IComparable? SortKey(T item, QueryContext context) => value(item, context);

    /// <summary>True for "ya" or the field's name, false for "tidak" or "tidak" + its name; null for anything else.</summary>
    private bool? Read(string text)
    {
        var words = QueryText.Words(text);
        if (Yes.Contains(words))
        {
            return true;
        }

        if (No.Contains(words))
        {
            return false;
        }

        var (asked, negated) = QueryText.WithoutNot(words);
        return Words.Contains(QueryText.Words(asked), StringComparer.Ordinal) ? !negated : null;
    }
}
