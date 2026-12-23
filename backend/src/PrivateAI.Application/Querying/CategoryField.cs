using System.Globalization;

namespace PrivateAI.Application.Querying;

/// <summary>
/// A field with a few known values (dept, kota, pendidikan). A filter takes one value or several ("Bekasi, Cikarang"),
/// "bukan …" for every other value, and "kosong" for items without one. Values are matched as the data writes them,
/// letter case, spaces and dashes aside ("s-1" is S1), also by initials ("QC" is Quality Control); a value that does not
/// exist is named with the values there are, instead of finding nobody without saying why.
/// </summary>
/// <param name="rank">Values in this order come first, in it (pendidikan SD … S3); others follow by name.</param>
/// <param name="clean">Turns a value as asked into the data's way of writing it ("Kota Bekasi" into "Bekasi").</param>
/// <param name="aliases">
/// Other names for one or several values ("tidak hadir" for Sakit and Cuti), read before "bukan …", so an alias that
/// starts with a negation is the alias.
/// </param>
/// <param name="ignores">True for a value that asks for nothing (status = "kehadiran"; see <see cref="Field{T}.Ignores"/>).</param>
internal sealed class CategoryField<T>(
    string name,
    string label,
    IReadOnlyList<string> synonyms,
    Func<T, string?> value,
    IReadOnlyList<string>? rank = null,
    Func<string, string>? clean = null,
    IReadOnlyDictionary<string, IReadOnlyList<string>>? aliases = null,
    Func<string, bool>? ignores = null)
    : Field<T>(name, label, synonyms)
{
    private readonly Dictionary<string, IReadOnlyList<string>> _aliases =
        (aliases ?? new Dictionary<string, IReadOnlyList<string>>()).ToDictionary(alias => QueryText.Words(alias.Key), alias => alias.Value, StringComparer.Ordinal);

    // A value that may be the start of a longer one ("prod" for Produksi) needs at least this many letters.
    private const int MinPrefixLength = 3;

    public override bool CanGroup => true;

    public override bool Ignores(string text) => ignores?.Invoke(text) ?? false;

    /// <summary>
    /// True when <paramref name="text"/> is one of the ranked values or an alias: a value of this field also where it is
    /// another field's name (hari = "Minggu", not the week).
    /// </summary>
    public bool Knows(string text) =>
        Alias(text) is not null || (rank?.Any(ranked => QueryText.Key(ranked) == QueryText.Key(text)) ?? false);

    /// <summary>
    /// True when <paramref name="text"/> names every ranked value, by the values or their aliases ("hadir, sakit, cuti",
    /// "hadir, tidak hadir"): for a field whose values are all ranked, a filter that keeps every item.
    /// </summary>
    public bool NamesEveryRanked(string text)
    {
        if (rank is null)
        {
            return false;
        }

        var named = new HashSet<string>(StringComparer.Ordinal);
        foreach (var given in QueryText.Values(text))
        {
            if (Alias(given) is { } values)
            {
                named.UnionWith(values.Select(QueryText.Key));
            }
            else if (QueryText.WithoutNot(clean is null ? given : clean(given)) is (var asked, false)
                     && rank.FirstOrDefault(ranked => QueryText.Key(ranked) == QueryText.Key(asked)) is { } match)
            {
                named.Add(QueryText.Key(match));
            }
            else
            {
                return false;
            }
        }

        return rank.All(ranked => named.Contains(QueryText.Key(ranked)));
    }

    /// <summary>The item's value, trimmed; null when it has none.</summary>
    public string? ValueOf(T item) => value(item) is { } text && text.Trim() is { Length: > 0 } trimmed ? trimmed : null;

    /// <summary>Every value in <paramref name="items"/>, once, in <see cref="Group"/> order.</summary>
    public IReadOnlyList<string> Known(IReadOnlyList<T> items) =>
        [.. items.Select(ValueOf).OfType<string>()
            .GroupBy(QueryText.Key, StringComparer.Ordinal)
            .Select(group => group.First())
            .OrderBy(Rank)
            .ThenBy(known => known, StringComparer.OrdinalIgnoreCase)];

    public override FieldFilter<T> Filter(string text, IReadOnlyList<T> items, QueryContext context)
    {
        if (Alias(text) is { } whole)
        {
            return Keeping(whole, negated: false, text, []);
        }

        var (asked, negated) = QueryText.WithoutNot(text);
        if (QueryText.AsksForEmpty(asked))
        {
            return negated
                ? new FieldFilter<T>(item => ValueOf(item) is not null, $"{Label} recorded")
                : new FieldFilter<T>(item => ValueOf(item) is null, $"{Label} not recorded");
        }

        var known = Known(items);
        var found = new List<string>();
        var notes = new List<string>();
        foreach (var given in QueryText.Values(asked).Select(one => clean is null ? one : clean(one)))
        {
            if (Alias(given) is { } values)
            {
                found.AddRange(values);
            }
            else if (Match(given, known) is { } match)
            {
                found.Add(match);
            }
            else
            {
                notes.Add($"There is no {Label} '{given}'. The {Label} values in the data are: {string.Join(", ", known)}.");
            }
        }

        return Keeping(found, negated, asked, notes);
    }

    public override IComparable? SortKey(T item, QueryContext context) =>
        ValueOf(item) is { } known ? string.Create(CultureInfo.InvariantCulture, $"{Rank(known):D3}{known.ToUpperInvariant()}") : null;

    public override Buckets<T> Group(IReadOnlyList<T> items, QueryContext context)
    {
        var groups = Known(items)
            .Select(known => new Bucket<T>(known, [.. items.Where(item => QueryText.Key(ValueOf(item) ?? string.Empty) == QueryText.Key(known))]))
            .ToList();
        return new Buckets<T>(groups, [.. items.Where(item => ValueOf(item) is null)]);
    }

    /// <summary>The items whose value is one of <paramref name="found"/>, or every other item when <paramref name="negated"/>.</summary>
    private FieldFilter<T> Keeping(List<string> found, bool negated, string asked, List<string> notes)
    {
        var values = found.Distinct(StringComparer.Ordinal).ToList();
        var keys = values.Select(QueryText.Key).ToHashSet(StringComparer.Ordinal);
        var description = string.Create(CultureInfo.InvariantCulture,
            $"{Label} {(negated ? "not " : string.Empty)}{QueryText.Either(values.Count > 0 ? values : [asked])}");
        return new FieldFilter<T>(item => keys.Contains(QueryText.Key(ValueOf(item) ?? string.Empty)) != negated, description)
        {
            Notes = notes,
            FoundNothingAsked = values.Count == 0,
        };
    }

    /// <summary>The values an alias stands for, after <c>clean</c>; null when the text is no alias.</summary>
    private List<string>? Alias(string text)
    {
        var words = QueryText.Words(clean is null ? text : clean(text.Trim()));
        return _aliases.TryGetValue(words, out var values) ? [.. values] : null;
    }

    /// <summary>The known value <paramref name="given"/> means: the same letters and digits, its initials, or its unique start.</summary>
    private static string? Match(string given, IReadOnlyList<string> known)
    {
        var key = QueryText.Key(given);
        if (key.Length == 0)
        {
            return null;
        }

        return known.FirstOrDefault(value => QueryText.Key(value) == key)
            ?? known.FirstOrDefault(value => key.Length > 1 && QueryText.Initials(value) == key)
            ?? (key.Length >= MinPrefixLength && known.Where(value => QueryText.Key(value).StartsWith(key, StringComparison.Ordinal)).ToList() is [var only]
                ? only
                : null);
    }

    private int Rank(string known)
    {
        if (rank is null)
        {
            return 0;
        }

        var index = rank.ToList().FindIndex(ranked => QueryText.Key(ranked) == QueryText.Key(known));
        return index < 0 ? rank.Count : index;
    }
}
