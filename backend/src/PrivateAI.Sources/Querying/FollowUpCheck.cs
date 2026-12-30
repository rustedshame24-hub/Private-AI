using System.Text.RegularExpressions;
using PrivateAI.SharedKernel.Questions;
using PrivateAI.SharedKernel.Tools;

namespace PrivateAI.Sources.Querying;

/// <summary>
/// What a rewritten follow-up must keep whatever the data is: the numbers, names, months, period and chart the user wrote,
/// and no other period or code than an earlier question had. A message that only continues the earlier one must be completed.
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

    // What a question asks for, and the words that ask for the same. The model turned "berapa yang ...?" into "siapa saja ...".
    private static readonly (HashSet<string> Asked, HashSet<string> Same)[] Asking =
    [
        (new(StringComparer.Ordinal) { "siapa", "siapakah", "who" }, new(StringComparer.Ordinal) { "siapa", "siapakah", "who", "nama", "daftar", "list" }),
        (new(StringComparer.Ordinal) { "berapa", "berapakah" }, new(StringComparer.Ordinal) { "berapa", "berapakah", "jumlah", "total", "banyak", "many" }),
        (new(StringComparer.Ordinal) { "kapan", "when" }, new(StringComparer.Ordinal) { "kapan", "when", "tanggal" }),
    ];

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

        List<RewriteProblem> problems =
            [.. LostNumbers(rewrite), .. LostNames(rewrite), .. LostMonths(rewrite), .. LostAsking(rewrite), .. AddedCodes(rewrite)];
        if ((LostChart(rewrite) ?? CarriedChart(rewrite)) is { } chart)
        {
            problems.Add(chart);
        }

        if (CarriedGroup(rewrite) is { } group)
        {
            problems.Add(group);
        }

        problems.AddRange(LostEarlierForm(rewrite));
        if (PeriodProblem(rewrite, past) is { } period)
        {
            problems.Add(period);
        }

        return [.. problems.Distinct()];
    }

    /// <summary>The problem of words of the last message that are not in the rewrite.</summary>
    public static RewriteProblem Lost(string words) => new(RewriteProblemKind.LostWords, $"it lost \"{words}\" of the last message");

    /// <summary>The problem of words of the earlier question that still hold and are not in the rewrite.</summary>
    public static RewriteProblem LostOfEarlier(string words) =>
        new(RewriteProblemKind.LostCondition, $"it lost \"{words}\" of the earlier message, which still holds");

    /// <summary>
    /// "Yang di M-02 saja" or "mana yang tertunda?", returned as it was. A question of its own is not rewritten, so one that asks
    /// for something has to be completed; "oke makasih" asks for nothing and stays as it is.
    /// </summary>
    private static bool IsUnfinished(FollowUpRewrite rewrite)
    {
        var message = new QuestionText(rewrite.Message);
        return QueryText.Key(rewrite.Message) == QueryText.Key(rewrite.Rewritten)
            && (MessageWords.StartsAsContinuation(message) || message.Words.Any(MessageWords.Asks));
    }

    /// <summary>A day, a year, an amount or a code: every run of digits must still be there, with its zeros.</summary>
    private static IEnumerable<RewriteProblem> LostNumbers(FollowUpRewrite rewrite)
    {
        var kept = Digits().Matches(rewrite.Rewritten).Select(match => match.Value).ToHashSet(StringComparer.Ordinal);
        return Tokens(rewrite.Message)
            .Where(token => Digits().Matches(token).Any(match => !kept.Contains(match.Value)))
            .Select(Lost);
    }

    /// <summary>
    /// A code that is in neither message: the model copied the one of an example in its instructions, and the data had nothing
    /// under it. Told by its digits, as "r07" or "rak 12" may come back as "R-07" and "R-12".
    /// </summary>
    private static IEnumerable<RewriteProblem> AddedCodes(FollowUpRewrite rewrite)
    {
        var written = Digits().Matches($"{rewrite.Earlier} {rewrite.Message}").Select(match => match.Value).ToHashSet(StringComparer.Ordinal);
        return Code().Matches(rewrite.Rewritten)
            .Select(match => match.Value)
            .Where(code => !Word().Matches(code).Any(word => PeriodReader.MonthOf(word.Value) is not null)) // "Desember-2026"
            .Where(code => Digits().Matches(code).Any(match => !written.Contains(match.Value)))
            .Select(code => new RewriteProblem(
                RewriteProblemKind.AddedCondition,
                $"it names \"{code}\", but neither the last message nor an earlier one does: leave \"{code}\" out"));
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

    /// <summary>"Yang selesai apa saja?" after a pie asks for the orders themselves; with the pie carried along it drew the pie again.</summary>
    private static RewriteProblem? CarriedChart(FollowUpRewrite rewrite) =>
        AskedWith(rewrite.Message, MessageWords.AsksInWords) is { } asked
        && QuerySpecReader.ChartWordIn(rewrite.Message) is null
        && QuerySpecReader.ChartWordIn(rewrite.Rewritten) is { } chart
            ? Carried(chart, asked)
            : null;

    /// <summary>
    /// "Maksudnya yang tertunda" or "kalau Garut saja?" after a pie per shelf changes what is in it, so it stays a pie and stays
    /// per shelf. Measured with llama3.1:8b: without the pie the answer was only words, and without the shelf one slice of 100%.
    /// </summary>
    private static IEnumerable<RewriteProblem> LostEarlierForm(FollowUpRewrite rewrite)
    {
        if (!MessageWords.StartsAsContinuation(new QuestionText(rewrite.Message)) || AskedWith(rewrite.Message, MessageWords.AsksInWords) is not null)
        {
            yield break;
        }

        if (QuerySpecReader.ChartWordIn(rewrite.Message) is null
            && QuerySpecReader.ChartWordIn(rewrite.Rewritten) is null
            && QuerySpecReader.ChartWordIn(rewrite.Earlier) is { } chart)
        {
            yield return LostOfEarlier(chart);
        }

        if (GroupIn(rewrite.Message) is null
            && GroupIn(rewrite.Rewritten) is null
            && GroupIn(rewrite.Earlier) is { } group
            && !StillNames(rewrite.Rewritten, group))
        {
            yield return LostOfEarlier(group);
        }
    }

    /// <summary>
    /// Whether what was counted by is still there in another way: "perkota", or "rak R-12" after "per rak", which is one of them.
    /// "Menurut data" counts by nothing.
    /// </summary>
    private static bool StillNames(string rewritten, string group)
    {
        var by = group.Split(' ')[^1];
        return MessageWords.SaysNothing(by) || rewritten.Contains(by, StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>"Daftar pesanannya?" after a pie per shelf asks for the orders; with "per rak" they were counted instead.</summary>
    private static RewriteProblem? CarriedGroup(FollowUpRewrite rewrite) =>
        AskedWith(rewrite.Message, MessageWords.AsksOneByOne) is { } asked && GroupIn(rewrite.Message) is null && GroupIn(rewrite.Rewritten) is { } group
            ? Carried(group, asked)
            : null;

    private static RewriteProblem Carried(string words, string asked) => new(
        RewriteProblemKind.CarriedForm,
        $"it still has the \"{words}\" of the earlier message, while the last message asks \"{asked}\": leave \"{words}\" out");

    /// <summary>The word with which the message asks, also with "-nya" after it: "daftarnya".</summary>
    private static string? AskedWith(string message, Func<string, bool> asks)
    {
        var text = new QuestionText(message);
        return text.Words.Concat(MessageWords.WithSuffix(text)).FirstOrDefault(asks);
    }

    /// <summary>"per rak": the word that counts and what it counts by; <c>null</c> when the text counts by nothing.</summary>
    private static string? GroupIn(string text)
    {
        var words = new QuestionText(text).Words.ToList();
        var index = words.FindIndex(MessageWords.IsGrouping);
        return index >= 0 && index + 1 < words.Count ? $"{words[index]} {words[index + 1]}" : null;
    }

    /// <summary>Who, how many or when: the rewrite asks the same.</summary>
    private static IEnumerable<RewriteProblem> LostAsking(FollowUpRewrite rewrite)
    {
        var kept = new QuestionText(rewrite.Rewritten);
        var asked = new QuestionText(rewrite.Message);
        return Asking
            .Where(kind => !kept.Words.Any(word => kind.Same.Contains(MessageWords.WithoutSuffix(word))))
            .Select(kind => asked.Words.FirstOrDefault(kind.Asked.Contains))
            .OfType<string>()
            .Select(Lost);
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

    // Letters with two digits or more (R-07, SO-2025-0134), or five digits in a row; "Q4" is a period, and a date has at most four in a row.
    [GeneratedRegex(@"\b\p{L}+(?:-?\d{2,})+\b|\b\d{5,}\b")]
    private static partial Regex Code();

    // "8", "2026", "1-5", "1/12/2026"; not the digits of a code such as R-07.
    [GeneratedRegex(@"^\d+(?:[./:-]\d+)*$")]
    private static partial Regex LoneNumber();

    // A word that starts with a capital letter, not at the start of the message.
    [GeneratedRegex(@"(?<=\s)\p{Lu}\p{L}{2,}\b")]
    private static partial Regex CapitalWord();

    [GeneratedRegex(@"\p{L}+")]
    private static partial Regex Word();
}
