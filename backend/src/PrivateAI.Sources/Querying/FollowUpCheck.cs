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
        "hari", "tanggal", "tgl", "besok", "besoknya", "kemarin", "kemarinnya", "lusa", "sebelumnya", "berikutnya", "selanjutnya",
        "setelahnya", "sesudahnya", "day", "date", "previous", "following",
    };

    // How a message starts that says nothing by itself. As users type it: "yng", "kalo".
    private static readonly HashSet<string> Continuations = new(StringComparer.Ordinal)
    {
        "yang", "yng", "yg", "kalau", "kalo", "klo", "bagaimana dengan", "bagaimana kalau", "gimana dengan", "gimana kalau", "gimana kalo",
    };

    // How a message starts that goes on with the earlier one, besides the continuations.
    private static readonly HashSet<string> Linking = new(StringComparer.Ordinal) { "dan", "lalu", "terus", "trus", "and", "then" };

    // They point at what an earlier question was about: "barang tersebut".
    private static readonly HashSet<string> PointingBack = new(StringComparer.Ordinal)
    {
        "itu", "tersebut", "tsb", "tadi", "barusan", "mereka", "those", "them", "these",
    };

    private static readonly HashSet<string> GroupingWords = new(StringComparer.Ordinal)
    {
        "per", "tiap", "setiap", "berdasarkan", "bedasarkan", "berdasar", "menurut", "by",
    };

    // They say what the user wants to know of the items.
    private static readonly HashSet<string> RequestWords = new(StringComparer.Ordinal)
    {
        "siapa", "siapakah", "berapa", "berapakah", "mana", "kapan", "apa", "jumlah", "total", "daftar", "data", "rata", "persen",
        "persentase", "urutkan", "rangkum", "rangkuman", "ringkasan", "summary", "tampilkan", "who", "which", "when", "how", "count",
        "list", "show", "number", "average", "percentage",
    };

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

    /// <summary>
    /// What a rewrite adds to a new question. One that names the items it is about and what it wants of them is about all of
    /// them, whatever was asked before. Measured with llama3.1:8b, 3 of 3: "pie chart barang per rak" after "barang apa saja
    /// yang ada di rak A?" came back for rak A only.
    /// </summary>
    /// <param name="items">How a question names the items: "barang", "semua barang".</param>
    public static IEnumerable<RewriteProblem> AddedToNewQuestion(FollowUpRewrite rewrite, IEnumerable<string> items)
    {
        ArgumentNullException.ThrowIfNull(rewrite);

        if (!IsNewQuestion(rewrite.Message, items))
        {
            return [];
        }

        var written = new QuestionText(rewrite.Message).Words.ToHashSet(StringComparer.Ordinal);
        var earlier = rewrite.Earlier.SelectMany(question => new QuestionText(question).Words).ToHashSet(StringComparer.Ordinal);
        List<string> added =
        [
            .. new QuestionText(rewrite.Rewritten).Words
                .Where(word => earlier.Contains(word) && !written.Contains(word) && !QuestionText.NamesNothing(word))
                .Distinct(StringComparer.Ordinal),
        ];
        return added.Count == 0
            ? []
            :
            [
                new(RewriteProblemKind.AddedCondition,
                    $"it adds \"{string.Join(' ', added)}\" of an earlier message, but the last message is a new question: return it unchanged"),
            ];
    }

    /// <summary>
    /// Only when the words leave no doubt: a chart must say what it is per, as "bikin grafik barang" may well ask for a chart of
    /// what was just listed.
    /// </summary>
    private static bool IsNewQuestion(string message, IEnumerable<string> items)
    {
        var words = new QuestionText(message).Words.ToList();
        return words.Count > 0
            && !OnlyContinues(message)
            && !Linking.Contains(words[0])
            && !words.Any(PointingBack.Contains)
            && (words.Any(GroupingWords.Contains) || (!QuerySpecReader.NamesChart(message) && words.Any(RequestWords.Contains)))
            && items.Any(item => QueryText.HasPhrase(message, item));
    }

    /// <summary>The problem of words of the last message that are not in the rewrite.</summary>
    public static RewriteProblem Lost(string words) => new(RewriteProblemKind.LostWords, $"it lost \"{words}\" of the last message");

    /// <summary>
    /// "Yang di M-02 saja", returned as it was. Whether another unchanged message is a new question the code cannot tell; one
    /// that starts like this is none. When it is after all, the message is used as written, as it would have been anyway.
    /// </summary>
    private static bool IsUnfinished(FollowUpRewrite rewrite) =>
        OnlyContinues(rewrite.Message) && QueryText.Key(rewrite.Message) == QueryText.Key(rewrite.Rewritten);

    /// <summary>Whether the message starts in a way that says nothing by itself: "kalau", "yang", "bagaimana dengan".</summary>
    private static bool OnlyContinues(string message)
    {
        var words = Tokens(message).Take(2).Select(word => word.ToLowerInvariant()).ToList();
        return words.Count > 0 && (Continuations.Contains(words[0]) || Continuations.Contains(string.Join(' ', words)));
    }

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

        var earlier = rewrite.Earlier.Select(question => (Text: question, Mentions: PeriodMentions.Find(question, rewrite.Today, past))).ToList();
        var known = earlier.SelectMany(question => question.Mentions.Periods).ToHashSet();
        if (rewritten.Periods.All(known.Contains))
        {
            return null;
        }

        if (known.Count > 0)
        {
            return new RewriteProblem(RewriteProblemKind.ChangedPeriod,
                "it changes the period: the last message names none, so the period stays exactly as the earlier message wrote it");
        }

        // "Dari 1/12/2026": an earlier question may have named the days in a way the code does not read.
        return earlier.Any(question => MayNameTime(question.Text, question.Mentions))
            ? null
            : new RewriteProblem(RewriteProblemKind.AddedPeriod,
                "it names a period, but neither the last message nor an earlier one does: leave the period out");
    }

    /// <summary>Whether the text may say when, also in a way the code cannot work out: a number by itself, or a word for a day.</summary>
    private static bool MayNameTime(string text, PeriodMentions mentions) =>
        mentions.NamesTime || Tokens(text).Any(token => LoneNumber().IsMatch(token) || DayWords.Contains(token.ToLowerInvariant()));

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
