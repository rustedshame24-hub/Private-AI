using System.Text.RegularExpressions;
using PrivateAI.SharedKernel.Tools;

namespace PrivateAI.Sources.Querying;

/// <summary>
/// What a rewritten follow-up must keep whatever the data is: the numbers, names, months, period and chart the user wrote,
/// and no other period than the one an earlier question had. A message that only continues the earlier one must be completed.
/// A toolbox adds the words that mean something in its own data.
/// </summary>
/// <remarks>
/// Measured with llama3.1:8b, once or twice each: "siapa yang cuti tanggal 10 sampai 11 Desember" came back with the earlier
/// question's "tanggal 1 sampai 5"; "kalau Produksi?" after a question about Gudang as "kalau Gudang?" (qwen3:8b); "bikin pie
/// untuk november 2026" without "pie"; and "bikin pie" after 1 to 5 December as the whole month. "Yang di M-02 saja" after
/// "work order mana yang masih terbuka?" came back unchanged 7 of 20 times, and "terbuka" was lost.
/// Only what the code can read is refused: a rewrite thrown away loses everything the earlier question said, which is worse
/// than a period nobody checked.
/// </remarks>
internal static partial class FollowUpCheck
{
    private static readonly char[] Punctuation = ['?', '!', '.', ',', ';', ':', '(', ')', '"', '\'', '`', '“', '”', '‘', '’'];

    // They point at a day without naming one the code can work out: "besoknya", "hari berikutnya", "tanggal 8".
    private static readonly HashSet<string> DayWords = new(StringComparer.Ordinal)
    {
        "tanggal", "tgl", "besok", "besoknya", "kemarin", "kemarinnya", "lusa", "sebelumnya", "berikutnya", "selanjutnya",
        "setelahnya", "sesudahnya", "date", "previous", "following",
    };

    // They may point at a day ("hari Senin") or only count ("berapa hari").
    private static readonly HashSet<string> Days = new(StringComparer.Ordinal) { "hari", "day" };

    /// <summary>The problems of a rewrite; none when it kept everything.</summary>
    /// <param name="past">
    /// Whether a month without a year is the last one there was. Both texts are read the same way, so it only matters to the
    /// same month written once with its year and once without.
    /// </param>
    public static List<RewriteProblem> Problems(FollowUpRewrite rewrite, bool past)
    {
        ArgumentNullException.ThrowIfNull(rewrite);

        if (IsUnfinished(rewrite))
        {
            return
            [
                new(RewriteProblemKind.Unfinished,
                    "it is the last message unchanged, but that message only continues the earlier one: add what the earlier message asks about, with its conditions"),
            ];
        }

        List<RewriteProblem> problems = [.. LostNumbers(rewrite), .. LostNames(rewrite), .. LostMonths(rewrite)];
        if (LostChart(rewrite) is { } chart)
        {
            problems.Add(chart);
        }

        if (PeriodProblem(rewrite, past) is { } period)
        {
            problems.Add(period);
        }

        return [.. problems.Distinct()];
    }

    /// <summary>The problem of words of the last message that are not in the rewrite.</summary>
    public static RewriteProblem Lost(string words) => new(RewriteProblemKind.LostWords, $"it lost \"{words}\" of the last message");

    /// <summary>
    /// "Yang di M-02 saja", returned as it was. Whether another unchanged message is a new question the code cannot tell; one
    /// that starts like this is none. When it is after all, the message is used as written, as it would have been anyway.
    /// </summary>
    private static bool IsUnfinished(FollowUpRewrite rewrite) =>
        MessageWords.StartsAsContinuation(new QuestionText(rewrite.Message)) && QueryText.Key(rewrite.Message) == QueryText.Key(rewrite.Rewritten);

    /// <summary>A day, a year, an amount or a code: every run of digits must still be there, with its zeros.</summary>
    private static IEnumerable<RewriteProblem> LostNumbers(FollowUpRewrite rewrite)
    {
        var kept = Digits().Matches(rewrite.Rewritten).Select(match => match.Value).ToHashSet(StringComparer.Ordinal);
        return Tokens(rewrite.Message)
            .Where(token => Digits().Matches(token).Any(match => !kept.Contains(match.Value)))
            .Select(Lost);
    }

    /// <summary>A capitalized word after the first: a department, a city, a name.</summary>
    private static IEnumerable<RewriteProblem> LostNames(FollowUpRewrite rewrite)
    {
        var kept = Word().Matches(rewrite.Rewritten).Select(match => match.Value).ToHashSet(StringComparer.OrdinalIgnoreCase);
        return CapitalWord().Matches(rewrite.Message).Select(match => match.Value).Where(word => !kept.Contains(word)).Select(Lost);
    }

    /// <summary>A month by any of its names, so "des" may come back as "Desember".</summary>
    private static IEnumerable<RewriteProblem> LostMonths(FollowUpRewrite rewrite)
    {
        var kept = Word().Matches(rewrite.Rewritten).Select(match => PeriodReader.MonthOf(match.Value)).OfType<int>().ToHashSet();
        return Word().Matches(rewrite.Message)
            .Select(match => match.Value)
            .Where(word => PeriodReader.MonthOf(word) is { } month && !kept.Contains(month))
            .Select(Lost);
    }

    /// <summary>A pie stays a pie under any of its names, and a chart stays a chart.</summary>
    private static RewriteProblem? LostChart(FollowUpRewrite rewrite)
    {
        if (QuerySpecReader.PieWordIn(rewrite.Message) is { } pie && QuerySpecReader.PieWordIn(rewrite.Rewritten) is null)
        {
            return Lost(pie);
        }

        return QuerySpecReader.ChartWordIn(rewrite.Message) is { } chart && QuerySpecReader.ChartWordIn(rewrite.Rewritten) is null ? Lost(chart) : null;
    }

    private static RewriteProblem? PeriodProblem(FollowUpRewrite rewrite, bool past)
    {
        var message = PeriodMentions.Find(rewrite.Message, rewrite.Today, past);
        var rewritten = PeriodMentions.Find(rewrite.Rewritten, rewrite.Today, past);
        if (MayNameTime(rewrite.Message, message))
        {
            var keeps = rewritten.Periods.Count > 0 ? message.Periods.All(rewritten.Periods.Contains) : MayNameTime(rewrite.Rewritten, rewritten);
            return message.Periods.Count == 0 || keeps
                ? null
                : new RewriteProblem(RewriteProblemKind.LostPeriod, "it does not keep the period the last message names");
        }

        if (rewritten.Periods.Count == 0)
        {
            return null;
        }

        var earlier = PeriodMentions.Find(rewrite.Earlier, rewrite.Today, past);
        if (rewritten.Periods.All(earlier.Periods.Contains))
        {
            return null;
        }

        if (earlier.Periods.Count > 0)
        {
            return new RewriteProblem(RewriteProblemKind.ChangedPeriod,
                "it changes the period: the last message names none, so the period stays exactly as the earlier message wrote it");
        }

        // "Dari 1/12/2026": the earlier question may have named the days in a way the code does not read.
        return MayNameTime(rewrite.Earlier, earlier)
            ? null
            : new RewriteProblem(RewriteProblemKind.AddedPeriod,
                "it names a period, but neither the last message nor an earlier one does: leave the period out");
    }

    /// <summary>Whether the text may say when, also in a way the code cannot work out: a number by itself, or a word for a day.</summary>
    private static bool MayNameTime(string text, PeriodMentions mentions) =>
        mentions.NamesTime || NamesDay(text) || Tokens(text).Any(token => LoneNumber().IsMatch(token) || Days.Contains(token.ToLowerInvariant()));

    /// <summary>Whether the text points at a day: "tanggal 8", "hari berikutnya"; not "berapa hari".</summary>
    public static bool NamesDay(string text) => Tokens(text).Any(token => DayWords.Contains(token.ToLowerInvariant()));

    private static IEnumerable<string> Tokens(string text) =>
        text.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries).Select(token => token.Trim(Punctuation)).Where(token => token.Length > 0);

    [GeneratedRegex(@"\d+")]
    private static partial Regex Digits();

    // "8", "2026", "1-5", "1/12/2026"; not the digits of a code such as R-07.
    [GeneratedRegex(@"^\d+(?:[./:-]\d+)*$")]
    private static partial Regex LoneNumber();

    // A word that starts with a capital letter, not at the start of the message.
    [GeneratedRegex(@"(?<=\s)\p{Lu}\p{L}{2,}\b")]
    private static partial Regex CapitalWord();

    [GeneratedRegex(@"\p{L}+")]
    private static partial Regex Word();
}
