using System.Text.RegularExpressions;

namespace PrivateAI.Sources.Querying;

/// <summary>The periods a question names, read by code. <see cref="PeriodReader"/> reads one period; this finds them in a sentence.</summary>
/// <param name="NamesTime">
/// Whether the question says anything about time. "Per bulan" does not: it says how to group.
/// </param>
/// <param name="Periods">
/// Every period, once. Empty while <see cref="NamesTime"/> is true when the code cannot work it out for certain, such as
/// "sejak Oktober" or "minggu pertama Desember": reading that as the whole month would answer another question.
/// </param>
internal sealed partial record PeriodMentions(bool NamesTime, IReadOnlyList<(DateOnly First, DateOnly Last)> Periods)
{
    private const int LongestPhrase = 8;
    private const string Until = "sampai";
    private const string Day = "hari";

    /// <summary>The periods as the text writes them, in its order: "bulan Desember 2026". None when <see cref="Periods"/> has none.</summary>
    public IReadOnlyList<string> Phrases { get; private init; } = [];

    /// <summary>The other words of the text.</summary>
    public string Rest { get; private init; } = string.Empty;

    // "per bulan", "tiap minggu": how to group, not when.
    private static readonly HashSet<string> GroupingWords = new(StringComparer.Ordinal) { "per", "tiap", "setiap", "berapa", "by", "each", "every" };

    private static readonly HashSet<string> QuestionWords = new(StringComparer.Ordinal) { "apa", "mana", "which" };

    private static readonly HashSet<string> Units = new(StringComparer.Ordinal)
    {
        "minggu", "pekan", "bulan", "tahun", "kuartal", "triwulan", "semester", "week", "month", "year", "quarter",
    };

    // They take a part of the period after them, or everything on one side of it.
    private static readonly HashSet<string> Bounds = new(StringComparer.Ordinal)
    {
        "sejak", "semenjak", "mulai", "sebelum", "sesudah", "setelah", Until, "hingga", "s/d", "awal", "akhir", "pertengahan",
        "since", "before", "after", "until",
    };

    // The same, but only after a unit: "minggu pertama Desember", not "work order terakhir bulan ini".
    private static readonly HashSet<string> Ordinals = new(StringComparer.Ordinal)
    {
        "pertama", "kedua", "ketiga", "keempat", "kelima", "terakhir",
    };

    private static readonly HashSet<string> JoinedToDates = new(StringComparer.Ordinal) { Until, "hingga", "s/d", "dengan", "to" };

    public static PeriodMentions Find(string question, DateOnly today, bool past)
    {
        ArgumentNullException.ThrowIfNull(question);

        var spelledOut = MonthRange().Replace(
            DayRange().Replace(question, $"$1 {Until} $2"),
            range => PeriodReader.IsMonth(range.Groups["from"].Value) && PeriodReader.IsMonth(range.Groups["to"].Value)
                ? $"{range.Groups["from"]}{range.Groups["year"]} {Until} {range.Groups["to"]}"
                : range.Value);
        var written = Word().Matches(spelledOut).Select(match => match.Value).ToArray();
        var words = written.Select(word => word.ToLowerInvariant()).ToArray();
        var unclear = new PeriodMentions(NamesTime: true, []) { Rest = question };
        var covered = new bool[words.Length];
        var periods = new List<(DateOnly First, DateOnly Last)>();
        var phrases = new SortedList<int, string>();
        for (var length = Math.Min(LongestPhrase, words.Length); length > 0; length--)
        {
            for (var start = 0; start + length <= words.Length; start++)
            {
                if (covered.AsSpan(start, length).Contains(true) || Read(words.AsSpan(start, length), today, past) is not { } period || Groups(words, start))
                {
                    continue;
                }

                if (IsBounded(words, start))
                {
                    return unclear;
                }

                covered.AsSpan(start, length).Fill(true);
                periods.Add(period);
                phrases.Add(start, string.Join(' ', written.AsSpan(start, length).ToArray()));
            }
        }

        var hasMore = Enumerable.Range(0, words.Length).Any(index => !covered[index] && IsTime(words, index));
        return hasMore
            ? unclear
            : new PeriodMentions(NamesTime: periods.Count > 0, [.. periods.Distinct()])
            {
                Phrases = [.. phrases.Values],
                Rest = string.Join(' ', written.Where((_, index) => !covered[index])),
            };
    }

    private static (DateOnly First, DateOnly Last)? Read(ReadOnlySpan<string> words, DateOnly today, bool past)
    {
        var hasDate = false;
        foreach (var word in words)
        {
            hasDate |= PeriodReader.IsDate(word);
        }

        // PeriodReader finds dates between any other words; here the phrase must be the dates and nothing else.
        if (hasDate)
        {
            foreach (var word in words)
            {
                if (!PeriodReader.IsDate(word) && !JoinedToDates.Contains(word))
                {
                    return null;
                }
            }

            if (JoinedToDates.Contains(words[0]) || JoinedToDates.Contains(words[^1]))
            {
                return null;
            }
        }

        return PeriodReader.Read(string.Join(' ', words), today, past);
    }

    private static bool IsBounded(string[] words, int start) =>
        start > 0 && (Bounds.Contains(words[start - 1])
            || IsDay(words[start - 1]) // "31 November": a day that does not exist, not all of November.
            || (start > 1 && Ordinals.Contains(words[start - 1]) && (words[start - 2] == Day || Units.Contains(words[start - 2]))));

    private static bool IsDay(string word) => word.Length <= 2 && word.All(char.IsDigit);

    private static bool Groups(string[] words, int start) => start > 0 && GroupingWords.Contains(words[start - 1]);

    private static bool IsTime(string[] words, int index)
    {
        if (Groups(words, index) || (index + 1 < words.Length && QuestionWords.Contains(words[index + 1])))
        {
            return false;
        }

        return words[index] == Day
            ? index > 0 && words[index - 1].All(char.IsDigit)
            : Units.Contains(words[index]) || PeriodReader.IsMonth(words[index]) || PeriodReader.IsDate(words[index]);
    }

    [GeneratedRegex(@"[\p{L}\p{Nd}]+(?:[-/][\p{L}\p{Nd}]+)*")]
    private static partial Regex Word();

    // "1-5 Desember", but not a part of 2026-12-01.
    [GeneratedRegex(@"(?<![\p{L}\d-])(\d{1,2})\s*[-–]\s*(\d{1,2})(?=\s+\p{L})")]
    private static partial Regex DayRange();

    // "Okt-Des 2026", "Oktober 2026 - Desember 2026".
    [GeneratedRegex(@"(?<![\p{L}\d-])(?<from>\p{L}+)(?<year>\s+(?:19|20)\d{2})?\s*[-–]\s*(?<to>\p{L}+)(?![\p{L}-])")]
    private static partial Regex MonthRange();
}
