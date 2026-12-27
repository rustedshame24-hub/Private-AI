using System.Text;
using System.Text.RegularExpressions;

namespace PrivateAI.Sources.Querying;

/// <summary>How the words of a question are compared: written by users and models, with typos, case and spacing of their own.</summary>
internal static partial class QueryText
{
    // Words that turn a filter into "everything except": "bukan Produksi", "selain Gudang".
    private static readonly string[] NotWords = ["bukan ", "selain ", "kecuali ", "tidak ", "non ", "not ", "except ", "!"];

    // Small models fill every argument they are offered, often with a made-up value (measured with the attendance tools).
    private static readonly HashSet<string> Placeholders = new(StringComparer.Ordinal)
    {
        "-", "*", "?", "unknown", "none", "null", "n/a", "na", "all", "any", "semua", "default", "tidak ada", "tidak diketahui",
    };

    // Words that ask for the records without a value: "kosong", "belum ada".
    private static readonly HashSet<string> EmptyWords = new(StringComparer.OrdinalIgnoreCase)
    {
        "kosong", "belum ada", "belum diisi", "tidak tercatat", "tidak diisi", "empty", "missing", "null",
    };

    /// <summary>Lower case, "_" as a space, single spaces: "Masa_Kerja " and "masa kerja" are the same words.</summary>
    public static string Words(string text)
    {
        ArgumentNullException.ThrowIfNull(text);
        return Spaces().Replace(text.Replace('_', ' ').Trim().ToLowerInvariant(), " ");
    }

    /// <summary>Letters and digits only, lower case: "S-1", "s1" and "S 1" are one value, as are "quality control" and "Quality Control".</summary>
    public static string Key(string text)
    {
        ArgumentNullException.ThrowIfNull(text);
        var key = new StringBuilder(text.Length);
        foreach (var character in text.Where(char.IsLetterOrDigit))
        {
            key.Append(char.ToLowerInvariant(character));
        }

        return key.ToString();
    }

    /// <summary>The first letter of each word, lower case: "Quality Control" is "qc".</summary>
    public static string Initials(string text) => string.Concat(Word().Matches(text).Select(word => char.ToLowerInvariant(word.Value[0])));

    /// <summary>
    /// True when <paramref name="text"/> holds <paramref name="part"/>, letter case, spaces and punctuation aside, or
    /// words whose initials are <paramref name="part"/> ("ITB" in "S1 Kimia, Institut Teknologi Bandung").
    /// </summary>
    public static bool Holds(string text, string part)
    {
        var key = Key(part);
        if (key.Length == 0)
        {
            return false;
        }

        if (Key(text).Contains(key, StringComparison.Ordinal))
        {
            return true;
        }

        var initials = Initials(text);
        return key.Length > 1 && key.All(char.IsLetter) && !part.Trim().Contains(' ', StringComparison.Ordinal)
            && initials.Contains(key, StringComparison.Ordinal);
    }

    /// <summary>Several values in one argument: "Bekasi, Cikarang", "S1 atau D3", "S1 dan D3" (both mean either).</summary>
    public static IReadOnlyList<string> Values(string text) =>
        [.. ValueSeparator().Split(text).Select(value => value.Trim()).Where(value => value.Length > 0)];

    /// <summary>The text without a leading "bukan"/"selain", and whether it had one.</summary>
    public static (string Text, bool Negated) WithoutNot(string text)
    {
        var trimmed = text.Trim();
        foreach (var word in NotWords.Where(word => trimmed.StartsWith(word, StringComparison.OrdinalIgnoreCase)))
        {
            return (trimmed[word.Length..].Trim(), true);
        }

        return (trimmed, false);
    }

    /// <summary>The text without the word at its end that only narrows: "Gudang saja" is "Gudang".</summary>
    public static string WithoutOnly(string text) => OnlyAtEnd().Replace(text.Trim(), string.Empty);

    /// <summary>True when the text asks for records that have no value: "kosong", "belum ada".</summary>
    public static bool AsksForEmpty(string text) => EmptyWords.Contains(text.Trim());

    /// <summary>
    /// True when <paramref name="phrase"/> is in <paramref name="text"/> as whole words, punctuation aside: "umur" is in
    /// "kelompok umur," but not in "umurnya".
    /// </summary>
    public static bool HasPhrase(string text, string phrase) =>
        $" {Plain(text)} ".Contains($" {Plain(phrase)} ", StringComparison.Ordinal);

    /// <summary>Words that fill an argument without giving a value: "semua", "-", "unknown".</summary>
    /// <param name="alsoNothing">Words that give none for the data asked about; see <see cref="FieldCatalog{T}.AsksForAll"/>.</param>
    public static bool IsPlaceholder(string text, IReadOnlyCollection<string>? alsoNothing = null)
    {
        var words = Words(text);
        return Placeholders.Contains(words) || alsoNothing?.Contains(words) == true;
    }

    /// <summary>
    /// Whether <paramref name="asked"/> means the item with this code or name. With digits it is a code, matched whole
    /// ("K-002", "k002"; digits alone when they are all of its digits, "002"); otherwise (part of) a name.
    /// </summary>
    public static bool IsCodeOrName(string code, string name, string asked)
    {
        ArgumentNullException.ThrowIfNull(asked);

        var key = Key(asked);
        if (!asked.Any(char.IsAsciiDigit))
        {
            return Key(name).Contains(key, StringComparison.Ordinal);
        }

        var known = Key(code);
        return known == key || (key.All(char.IsAsciiDigit) && string.Concat(known.Where(char.IsAsciiDigit)) == key);
    }

    /// <summary>"A", "A or B", "A, B or C".</summary>
    public static string Either(IReadOnlyList<string> values) =>
        values.Count <= 1 ? string.Concat(values) : $"{string.Join(", ", values.Take(values.Count - 1))} or {values[^1]}";

    private static string Plain(string text) => Spaces().Replace(Punctuation().Replace(Words(text), " "), " ").Trim();

    [GeneratedRegex(@"\s+")]
    private static partial Regex Spaces();

    [GeneratedRegex(@"\p{L}[\p{L}\p{Nd}]*")]
    private static partial Regex Word();

    [GeneratedRegex(@"\s+(?:saja|aja|doang|only)$", RegexOptions.IgnoreCase)]
    private static partial Regex OnlyAtEnd();

    [GeneratedRegex(@"[,.;:!?()\[\]""'`]+")]
    private static partial Regex Punctuation();

    [GeneratedRegex(@"\s*(?:,|;|/|&|\batau\b|\bdan\b|\bor\b|\band\b)\s*", RegexOptions.IgnoreCase)]
    private static partial Regex ValueSeparator();
}
