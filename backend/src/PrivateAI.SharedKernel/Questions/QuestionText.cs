using System.Text.RegularExpressions;

namespace PrivateAI.SharedKernel.Questions;

/// <summary>
/// The words of a question, for looking up which ones mean something. Letter case, punctuation and the dash in a code are
/// left out, so "M-07", "m07" and "M-07?" are the same word.
/// </summary>
public sealed partial class QuestionText
{
    /// <summary>The place of a word that is not in the text.</summary>
    public const int Nowhere = -1;

    /// <summary>A word this short is too easily mistaken for another one.</summary>
    private const int MinLettersForTypo = 5;

    private const int MinLettersForTwoTypos = 8;

    /// <summary>How far before a word a negation still belongs to it: "belum selesai", "belum pada selesai".</summary>
    private const int NegationReach = 2;

    private static readonly HashSet<string> Negations = new(StringComparer.Ordinal)
    {
        "belum", "bukan", "tidak", "tak", "gak", "ga", "nggak", "ngga", "enggak", "engga", "selain", "kecuali", "tanpa",
        "not", "non", "except", "without",
    };

    // They are part of a longer expression ("sedang dikerjakan") but say nothing by themselves.
    private static readonly HashSet<string> Fillers = new(StringComparer.Ordinal)
    {
        "sedang", "sudah", "masih", "yang", "dan", "atau", "untuk", "dari", "akan", "paling", "belum", "tidak", "bukan",
    };

    // They ask, point, or mean everything; none of them names a value.
    private static readonly HashSet<string> QuestionWords = new(StringComparer.Ordinal)
    {
        "apa", "apakah", "saja", "aja", "mana", "siapa", "berapa", "kapan", "ada", "ini", "itu", "lagi", "lalu", "depan",
        "semua", "seluruh", "riwayat", "pernah", "what", "which", "who", "any", "all", "this", "last", "next",
    };

    private readonly string[] _words;

    public QuestionText(string text)
    {
        ArgumentNullException.ThrowIfNull(text);

        _words = [.. Word().Matches(text.ToLowerInvariant()).SelectMany(match => Split(match.Value))];
    }

    public int Length => _words.Length;

    public string this[int index] => _words[index];

    /// <summary>Whether the words hold a code, such as "M-07": letters or digits with at least one digit.</summary>
    public bool IsCode => _words is [var only] && only.Any(char.IsDigit);

    public static bool IsFiller(string word) => Fillers.Contains(word);

    /// <summary>Whether a word cannot name a value by itself: "apa", "yang", "semua".</summary>
    public static bool NamesNothing(string word) => Fillers.Contains(word) || QuestionWords.Contains(word);

    public IEnumerable<string> Words => _words;

    /// <summary>Where <paramref name="phrase"/> starts, all of its words in a row; empty when it is not there.</summary>
    public IEnumerable<int> PlacesOf(QuestionText phrase) =>
        phrase.Length == 0
            ? []
            : Enumerable.Range(0, Math.Max(0, Length - phrase.Length + 1))
                .Where(start => _words.AsSpan(start, phrase.Length).SequenceEqual(phrase._words));

    public bool Holds(QuestionText phrase) => PlacesOf(phrase).Any();

    /// <summary>Where a word like <paramref name="word"/> is, one or two typing mistakes aside; <see cref="Nowhere"/> when it is not there.</summary>
    public int PlaceOfLike(string word)
    {
        var exact = Array.IndexOf(_words, word);
        return exact >= 0 ? exact : Array.FindIndex(_words, candidate => IsTypoOf(candidate, word));
    }

    public bool IsNegation(int index) => Negations.Contains(_words[index]);

    /// <summary>Where the word is that denies what starts at <paramref name="index"/>, among the words <paramref name="covered"/> leaves free.</summary>
    public int? DenialOf(int index, IReadOnlySet<int> covered) =>
        Enumerable.Range(1, NegationReach)
            .Select(back => index - back)
            .Where(before => before >= 0 && !covered.Contains(before) && IsNegation(before))
            .Select(before => (int?)before)
            .FirstOrDefault();

    /// <summary>
    /// "komprsor" for "kompresor". Never for a word with a digit: M-07 and M-08 are one letter apart and two machines.
    /// </summary>
    public static bool IsTypoOf(string written, string word)
    {
        var shortest = Math.Min(written.Length, word.Length);
        if (shortest < MinLettersForTypo || written.Any(char.IsDigit) || word.Any(char.IsDigit))
        {
            return false;
        }

        var allowed = shortest < MinLettersForTwoTypos ? 1 : 2;
        return Math.Abs(written.Length - word.Length) <= allowed && Distance(written, word) <= allowed;
    }

    /// <summary>Letters to add, drop, replace or swap with their neighbour to turn one word into the other.</summary>
    private static int Distance(string from, string to)
    {
        var rows = new int[from.Length + 1, to.Length + 1];
        for (var i = 0; i <= from.Length; i++)
        {
            rows[i, 0] = i;
        }

        for (var j = 0; j <= to.Length; j++)
        {
            rows[0, j] = j;
        }

        for (var i = 1; i <= from.Length; i++)
        {
            for (var j = 1; j <= to.Length; j++)
            {
                var replace = rows[i - 1, j - 1] + (from[i - 1] == to[j - 1] ? 0 : 1);
                rows[i, j] = Math.Min(replace, Math.Min(rows[i - 1, j], rows[i, j - 1]) + 1);
                if (i > 1 && j > 1 && from[i - 1] == to[j - 2] && from[i - 2] == to[j - 1])
                {
                    rows[i, j] = Math.Min(rows[i, j], rows[i - 2, j - 2] + 1);
                }
            }
        }

        return rows[from.Length, to.Length];
    }

    // A dash keeps a code together (M-07) and separates words (per-departemen).
    private static string[] Split(string match) =>
        match.Any(char.IsDigit) ? [match.Replace("-", string.Empty, StringComparison.Ordinal)] : match.Split('-');

    [GeneratedRegex(@"[\p{L}\p{Nd}]+(?:-[\p{L}\p{Nd}]+)*")]
    private static partial Regex Word();
}
