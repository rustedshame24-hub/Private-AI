using PrivateAI.SharedKernel.Tables;

namespace PrivateAI.Sources.Querying;

/// <summary>
/// Everything the query engine knows about one kind of data: its fields, and how an item is written for the model.
/// The engine, the argument reader, the writer and the chart are the same for every catalog.
/// </summary>
internal abstract class FieldCatalog<T>
{
    /// <summary>Every field, in the order the tools' descriptions name them.</summary>
    public abstract IReadOnlyList<Field<T>> Fields { get; }

    /// <summary>What can be counted within each group or as a share of it (hitung = "jumlah terlambat", "persen hadir").</summary>
    public virtual IReadOnlyList<Condition<T>> Conditions => [];

    /// <summary>
    /// What a filter may hold that asks for every item, as <see cref="QueryText.Words"/>: "semua barang". The words that
    /// mean nothing for any data ("semua", "-") are in <see cref="QueryText.IsPlaceholder"/>.
    /// </summary>
    public virtual IReadOnlyCollection<string> AsksForAll => [];

    /// <summary>The word counted in group lines, for example "barang".</summary>
    public abstract string Noun { get; }

    /// <summary>One item and several, in the data's lines: "item", "items".</summary>
    public abstract (string Singular, string Plural) Items { get; }

    /// <summary>Where the data is from, as the lines name it: "the HR system".</summary>
    public abstract string Source { get; }

    /// <summary>Said once before a list, after the count; for example what an identifier means.</summary>
    public virtual string ListNote => string.Empty;

    /// <summary>How the items are ordered when nothing else was asked.</summary>
    public abstract IComparer<T> DefaultOrder { get; }

    /// <summary>The item's name, in the line naming every match.</summary>
    public abstract string Name(T item);

    /// <summary>The item in a count line: "Budi Santoso, NIK K-001".</summary>
    public abstract string Identify(T item);

    /// <summary>The item with every detail, one line for the model.</summary>
    public abstract string Line(T item, QueryContext context);

    /// <summary>What a table of items shows of each, in order; none for items that are not shown in one.</summary>
    public virtual IReadOnlyList<ItemColumn<T>> Columns => [];

    /// <summary>
    /// The field a superlative means when it names none: "tertua" alone is about umur. Null when the words name no
    /// superlative this catalog knows.
    /// </summary>
    public virtual Field<T>? FieldOfSuperlative(string words) => null;

    /// <summary>
    /// The field that names the items themselves (barang): only found by <see cref="Find"/> when no other field is,
    /// as "umur barang tertua" is about umur.
    /// </summary>
    public virtual Field<T>? ItemField => null;

    /// <summary>
    /// How much one item counts: 1, or for data that is already counted (the HR system's days per month, department and
    /// status) its number. Every count, share and chart adds these up.
    /// </summary>
    public virtual int Weight(T item) => 1;

    /// <summary>
    /// What "how many people" counts when items are not people (days: the people they are about); null when
    /// every item is one of what is counted.
    /// </summary>
    public virtual DistinctCount<T>? Distinct => null;

    /// <summary>What a chart is split by when the model gave no split; null for the field the question narrowed.</summary>
    public virtual Field<T>? DefaultChartGroup => null;

    /// <summary>True to fold the smallest slices of a pie into one last slice; false to draw bars instead.</summary>
    public virtual bool FoldsPieSlices => false;

    /// <summary>
    /// True to name every match in one sentence before a list (people: measured, small models otherwise leave some
    /// out); false where each line already names its item and the sentence only takes room.
    /// </summary>
    public virtual bool NamesEveryMatch => true;

    /// <summary>
    /// The query as this data set answers it: rules of its own, such as which charts make sense for it. The notes say
    /// what was changed, for the model to pass on.
    /// </summary>
    public virtual QuerySpec<T> Adjust(QuerySpec<T> spec) => spec;

    /// <summary>What to write after a group's count instead of its members' names; null for the names, empty for the count alone.</summary>
    public virtual string? GroupDetail(Field<T> groupedBy, IReadOnlyList<T> members, QueryContext context) => null;

    /// <summary>What <paramref name="items"/> count: their <see cref="Weight"/> added up.</summary>
    public int Weigh(IEnumerable<T> items) => items.Sum(Weight);

    /// <summary>
    /// The field <paramref name="words"/> name: its argument name, label or a synonym, as whole words; the longest
    /// match wins, so "ulang tahun kerja" is not "ulang tahun".
    /// </summary>
    public Field<T>? Find(string words) =>
        Fields
            .SelectMany(field => field.Words.Select(word => (Field: field, Word: word)))
            .Where(pair => QueryText.HasPhrase(words, pair.Word))
            .OrderBy(pair => pair.Field == ItemField)
            .ThenByDescending(pair => pair.Word.Length)
            .Select(pair => pair.Field)
            .FirstOrDefault();

    /// <summary>The field an argument is for: by its exact name first, then as <see cref="Find"/> reads it.</summary>
    public Field<T>? ForArgument(string argument)
    {
        var words = QueryText.Words(argument);
        return Fields.FirstOrDefault(field => field.Words.Contains(words, StringComparer.Ordinal)) ?? Find(words);
    }

    /// <summary>The condition <paramref name="words"/> name as whole words; the longest match wins, so "tidak hadir" is not "hadir".</summary>
    public Condition<T>? FindCondition(string words) =>
        Conditions
            .SelectMany(condition => condition.AllWords.Select(word => (Condition: condition, Word: word)))
            .Where(pair => QueryText.HasPhrase(words, pair.Word))
            .OrderByDescending(pair => pair.Word.Length)
            .Select(pair => pair.Condition)
            .FirstOrDefault();

    /// <summary>"dept, kota, pendidikan": the names of the fields that match <paramref name="which"/>.</summary>
    public string Names(Func<Field<T>, bool> which) => string.Join(", ", Fields.Where(which).Select(field => field.Name));
}

/// <summary>A column of a table of items, and what an item has in it; null when it has nothing there.</summary>
internal sealed record ItemColumn<T>(TableColumn Column, Func<T, QueryContext, string?> Cell);

/// <summary>Who is counted when "how many people" is asked about items that are not people.</summary>
/// <param name="Noun">What is counted: "orang".</param>
/// <param name="Key">Which one an item belongs to: the number of the person.</param>
/// <param name="Name">How one is named: "Budi Santoso (K-001)".</param>
/// <param name="Words">What a question or a model calls the count: "jumlah orang", "berapa orang".</param>
internal sealed record DistinctCount<T>(string Noun, Func<T, string> Key, Func<T, string> Name, IReadOnlyList<string> Words);
