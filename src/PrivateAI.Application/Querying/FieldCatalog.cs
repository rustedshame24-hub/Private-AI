namespace PrivateAI.Application.Querying;

/// <summary>
/// Everything the query engine knows about one kind of data: its fields, and how an item is written for the model.
/// The engine, the argument reader, the writer and the chart are the same for every catalog.
/// </summary>
internal abstract class FieldCatalog<T>
{
    /// <summary>Every field, in the order the tools' descriptions name them.</summary>
    public abstract IReadOnlyList<Field<T>> Fields { get; }

    /// <summary>The word counted in group lines, for example "karyawan".</summary>
    public abstract string Noun { get; }

    /// <summary>One item and several, in the data's lines: "employee", "employees".</summary>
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

    /// <summary>
    /// The field a superlative means when it names none: "tertua" alone is about umur. Null when the words name no
    /// superlative this catalog knows.
    /// </summary>
    public virtual Field<T>? FieldOfSuperlative(string words) => null;

    /// <summary>
    /// The field that names the items themselves (karyawan): only found by <see cref="Find"/> when no other field is,
    /// as "umur karyawan tertua" is about umur.
    /// </summary>
    public virtual Field<T>? ItemField => null;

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

    /// <summary>"dept, kota, pendidikan": the names of the fields that match <paramref name="which"/>.</summary>
    public string Names(Func<Field<T>, bool> which) => string.Join(", ", Fields.Where(which).Select(field => field.Name));
}
