namespace PrivateAI.Sources.Querying;

/// <summary>What derived values are worked out from: ages and anniversaries depend on today's date.</summary>
internal sealed record QueryContext(DateOnly Today)
{
    /// <summary>What the log is told about the run.</summary>
    public RunNotes Run { get; } = new();
}

/// <summary>
/// One thing that can be asked about the items of a data set (people: dept, umur, ulang tahun …): how a filter on it
/// is read, how items are ordered by it and, for some kinds, grouped by it. The query engine knows only fields, never
/// the data set, so a new question about a new field is one entry in a <see cref="FieldCatalog{T}"/>.
/// </summary>
/// <param name="name">The argument name the model uses, for example "masa_kerja".</param>
/// <param name="label">How the field is written for the model and in chart titles, for example "masa kerja".</param>
/// <param name="synonyms">Other words a question or a model uses for the field, for example "lama kerja".</param>
internal abstract class Field<T>(string name, string label, IReadOnlyList<string> synonyms)
{
    public string Name { get; } = name;

    public string Label { get; } = label;

    /// <summary>The name, the label and the synonyms, as <see cref="QueryText.Words"/>; what <see cref="FieldCatalog{T}.Find"/> compares.</summary>
    public IReadOnlyList<string> Words { get; } =
        [.. new[] { name, label }.Concat(synonyms).Select(QueryText.Words).Distinct(StringComparer.Ordinal)];

    /// <summary>True when items can be counted per value of this field.</summary>
    public virtual bool CanGroup => false;

    /// <summary>Whether its values follow each other in time, such as days or months, so a line can go along them. The days of the week do not.</summary>
    public bool IsOverTime { get; init; }

    /// <summary>
    /// True when a larger value means older or longer ago (umur, masa kerja); false when it means more recent (a year, a
    /// date). Decides what "terlama" and "terbaru" sort by.
    /// </summary>
    protected virtual bool LargerIsOlder => false;

    /// <summary>The filter <paramref name="text"/> asks for; <paramref name="items"/> are every item, for the values there are.</summary>
    public abstract FieldFilter<T> Filter(string text, IReadOnlyList<T> items, QueryContext context);

    /// <summary>What items are ordered by; null sorts last.</summary>
    public abstract IComparable? SortKey(T item, QueryContext context);

    /// <summary>The items per value, in the order counts and charts show them. Only when <see cref="CanGroup"/>.</summary>
    public virtual Buckets<T> Group(IReadOnlyList<T> items, QueryContext context) =>
        throw new NotSupportedException($"Items cannot be grouped by {Label}.");

    /// <summary>
    /// Whether <paramref name="words"/> ask for the largest value first ("tertua", "terlama", "z-a"), the smallest
    /// first ("termuda", "terbaru", "a-z"), or neither (null).
    /// </summary>
    public bool? ReadsHighFirst(string words) => SortWords.HighFirst(words, LargerIsOlder);

    /// <summary>
    /// True when <paramref name="text"/> fills the argument without asking for anything, for example words of the
    /// request given as a name ("nik,nama"); the filter is then left out.
    /// </summary>
    public virtual bool Ignores(string text) => false;

    /// <summary>Which way a sort goes, for the model: "highest first", "A to Z".</summary>
    public virtual string Direction(bool highFirst) => highFirst ? "Z to A" : "A to Z";
}

/// <summary>A filter on one field, read from what the model passed.</summary>
/// <param name="Matches">True for the items the filter keeps.</param>
/// <param name="Description">What was looked for, for the model: "dept Gudang", "umur 31 tahun or more".</param>
internal sealed record FieldFilter<T>(Func<T, bool> Matches, string Description)
{
    /// <summary>Why the text cannot be used, for the model to tell the user; the query is not run.</summary>
    public string? Error { get; init; }

    /// <summary>Facts about the values asked for, for example a department that does not exist.</summary>
    public IReadOnlyList<string> Notes { get; init; } = [];

    /// <summary>A detail to add to each listed item, for example the birthday in the period and the age turned.</summary>
    public Func<T, string?>? Annotate { get; init; }

    /// <summary>How the items are ordered when nothing else was asked, for example by birthday in the period.</summary>
    public Func<T, IComparable?>? Order { get; init; }

    /// <summary>True when the filter could not find any of the values it was given.</summary>
    public bool FoundNothingAsked { get; init; }
}

/// <summary>Filters that are not read from a value.</summary>
internal static class FieldFilters
{
    public static FieldFilter<T> Invalid<T>(string error) => new(_ => false, string.Empty) { Error = error };
}

/// <summary>The items per value of a field.</summary>
/// <param name="Groups">One group per value, in the order counts and charts show them; number fields include empty groups between the smallest and largest.</param>
/// <param name="NotRecorded">Items without a value for the field.</param>
internal sealed record Buckets<T>(IReadOnlyList<Bucket<T>> Groups, IReadOnlyList<T> NotRecorded);

/// <summary>The items with one value (or in one range of values) of a field.</summary>
internal sealed record Bucket<T>(string Label, IReadOnlyList<T> Members);

/// <summary>The words that say which way to sort.</summary>
internal static class SortWords
{
    // Older or longer ago first: for umur and masa kerja the largest value, for a year or a date the smallest.
    private static readonly string[] Older =
        ["tertua", "terlama", "paling tua", "paling lama", "paling awal", "pertama", "senior", "oldest", "longest", "earliest", "tua", "lama"];

    private static readonly string[] Newer =
        ["termuda", "terbaru", "terakhir", "paling muda", "paling baru", "junior", "youngest", "newest", "latest", "muda", "baru"];

    private static readonly string[] Larger =
        ["terbesar", "tertinggi", "terbanyak", "paling besar", "paling tinggi", "paling banyak", "paling sering", "tersering", "sering", "z-a", "za", "desc", "descending", "turun", "highest", "largest", "max", "maks", "besar", "tinggi"];

    private static readonly string[] Smaller =
        ["terkecil", "terendah", "tersedikit", "paling kecil", "paling rendah", "paling sedikit", "paling jarang", "terjarang", "jarang", "a-z", "az", "asc", "ascending", "naik", "lowest", "smallest", "min", "kecil", "rendah"];

    /// <summary>True for the largest value first, false for the smallest, null when the words do not say.</summary>
    public static bool? HighFirst(string words, bool largerIsOlder)
    {
        var said = QueryText.Words(words);
        return said switch
        {
            _ when HasAny(said, Larger) => true,
            _ when HasAny(said, Smaller) => false,
            _ when HasAny(said, Older) => largerIsOlder,
            _ when HasAny(said, Newer) => !largerIsOlder,
            _ => null,
        };
    }

    /// <summary>True when one of <paramref name="phrases"/> is in <paramref name="words"/> as whole words.</summary>
    public static bool HasAny(string words, IEnumerable<string> phrases) =>
        phrases.Any(phrase => QueryText.HasPhrase(words, phrase));
}
