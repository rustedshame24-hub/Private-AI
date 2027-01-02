using PrivateAI.SharedKernel.Messaging;
using PrivateAI.SharedKernel.Questions;

namespace PrivateAI.SharedKernel.Charts;

/// <summary>
/// The words for a chart and its kinds. What the user says about the kind is read here and not left to the model, which has to
/// choose the tool and the dates in the same step; its own choice counts when the user names no kind.
/// </summary>
public static class ChartWords
{
    private static readonly string[] Pies = ["pie", "pai", "lingkaran", "donut", "piechart"];
    // "line" alone is also the production line: "grafik downtime line A".
    private static readonly string[] Lines = ["garis", "line chart", "line graph", "linechart"];
    private static readonly string[] Bars = ["bar", "batang", "kolom", "column", "histogram", "barchart"];
    private static readonly string[] Any = ["chart", "charts", "grafik", "diagram", "graph", "bagan"];

    // They say how the bars of two things stand, and ask for no chart by themselves.
    private static readonly string[] Stacked = ["bertumpuk", "ditumpuk", "menumpuk", "stacked"];
    private static readonly string[] SideBySide = ["berdampingan", "bersebelahan", "bersisian", "side by side", "grouped", "groupedbar"];

    // These ask for a chart wherever they are. The others are words for other things too: "besi batang", "garis pantai".
    private static readonly Phrase[] Clear = Phrases(ChartKind.Bar, [.. Any, "pie", "pai", "donut", "piechart", "histogram", "line graph", "line chart", "linechart", "barchart"]);

    private static readonly Phrase[] Kinds =
    [
        .. Phrases(ChartKind.Pie, Pies), .. Phrases(ChartKind.Line, Lines), .. Phrases(ChartKind.Bar, [.. Bars, .. Stacked]),
        .. Phrases(ChartKind.GroupedBar, SideBySide),
    ];

    private static readonly Phrase[] Arrangements = [.. Phrases(ChartKind.Bar, Stacked), .. Phrases(ChartKind.GroupedBar, SideBySide)];

    private static readonly Phrase[] Asking = [.. Phrases(ChartKind.Bar, [.. Pies, .. Lines, .. Bars, .. Any])];

    // Something that goes up or down is drawn as a line, when it is to be drawn.
    private static readonly string[] Trends = ["tren", "trend"];

    /// <summary>The next kind named is the one to change to: "ubah pie tadi jadi batang".</summary>
    private static readonly HashSet<string> ChangesTo = new(StringComparer.Ordinal) { "jadi", "menjadi", "jdi", "jd", "ke", "to", "into" };

    private static readonly HashSet<string> Denying = new(StringComparer.Ordinal) { "jangan", "jgn", "jngan" };

    // What may stand between a denial and the kind it is about: "jangan pakai grafik pie".
    private static readonly HashSet<string> Between =
        new(["pakai", "pake", "usah", "perlu", "mau", "dalam", "bentuk", "yang", "use", "a", "as", .. Any], StringComparer.Ordinal);

    /// <summary>The single words that say that, or how, something is to be drawn.</summary>
    public static IEnumerable<string> Naming => Pies.Concat(Lines).Concat(Bars).Concat(Any).Where(word => !word.Contains(' ', StringComparison.Ordinal));

    /// <summary>The single words that say how the bars stand.</summary>
    public static IEnumerable<string> Arranging => Stacked.Concat(SideBySide).Where(word => !word.Contains(' ', StringComparison.Ordinal));

    /// <summary>The names of several words, which say that only together: "line" by itself may be a production line.</summary>
    public static IReadOnlyList<QuestionText> Together { get; } =
        [.. Lines.Concat(SideBySide).Where(words => words.Contains(' ', StringComparison.Ordinal)).Select(words => new QuestionText(words))];

    /// <summary>The word with which a text asks for a chart of any kind, its kind first; <c>null</c> when it asks for none.</summary>
    public static string? In(string text)
    {
        var words = Read(text, out _);
        return Asking.FirstOrDefault(phrase => words.Holds(phrase.Words))?.Text;
    }

    /// <summary>Whether the text asks for bars of two things: on top of each other, or side by side.</summary>
    public static bool IsOfTwo(string text)
    {
        var words = Read(text, out _);
        return Arrangements.Any(phrase => words.PlacesOf(phrase.Words).Any(place => !IsDenied(words, place)));
    }

    /// <summary>Whether a text is only a word for how bars stand, such as "bersebelahan".</summary>
    public static bool SaysHowBarsStand(string text)
    {
        var words = new QuestionText(text);
        return Arrangements.Any(phrase => phrase.Words.Words.SequenceEqual(words.Words, StringComparer.Ordinal));
    }

    /// <summary>
    /// The kind of chart a text names, with the word it does that with; <c>null</c> when it names none, or several and it does not
    /// say which. A kind that is denied ("bukan pie") or changed into another one is not named.
    /// </summary>
    public static (ChartKind Kind, string Word)? KindIn(string text)
    {
        var words = Read(text, out var changedAt);
        var named = Kinds
            .SelectMany(phrase => words.PlacesOf(phrase.Words).Select(place => (phrase.Kind, phrase.Text, Place: place)))
            .Where(kind => !IsDenied(words, kind.Place))
            .ToList();
        if (named.Exists(kind => kind.Place > changedAt))
        {
            named.RemoveAll(kind => kind.Place < changedAt);
        }

        // "Batang berdampingan" names one kind.
        if (named.Exists(kind => kind.Kind == ChartKind.GroupedBar))
        {
            named.RemoveAll(kind => kind.Kind == ChartKind.Bar);
        }

        // Lines and slices have no other way to stand.
        if (named.Exists(kind => kind.Kind is ChartKind.Line or ChartKind.Pie))
        {
            named.RemoveAll(kind => kind.Kind == ChartKind.GroupedBar);
        }

        if (named.Count == 0)
        {
            return Trends.FirstOrDefault(words.Words.Contains) is { } trend && AsksForOne(words) ? (ChartKind.Line, trend) : null;
        }

        return named.Select(kind => kind.Kind).Distinct().Count() == 1 ? (named[0].Kind, named[0].Text) : null;
    }

    /// <summary>The kind a model chose, in its own words; <c>null</c> when there is no such kind.</summary>
    public static ChartKind? Read(string? written)
    {
        var words = new QuestionText(written ?? string.Empty);
        return Holds(Pies) ? ChartKind.Pie
            : Holds(SideBySide) ? ChartKind.GroupedBar
            : Holds([.. Lines, "line"]) ? ChartKind.Line
            : Holds([.. Bars, .. Stacked, .. Any]) ? ChartKind.Bar
            : null;

        bool Holds(IEnumerable<string> phrases) => phrases.Any(phrase => words.Holds(new QuestionText(phrase)));
    }

    /// <summary>
    /// The kind a tool is run with: what the question names, else what the model chose. A chart the question clearly asks for and the
    /// model left out is filled in, as bars when no kind is named.
    /// </summary>
    /// <param name="given">What the model wrote; <c>null</c> when it asked for no chart.</param>
    /// <returns><c>null</c> for no chart.</returns>
    public static string? Asked(string question, string? given)
    {
        var named = KindIn(question)?.Kind;
        if (given is null)
        {
            return AsksForOne(Read(question, out _)) ? EnumCode.Of(named ?? ChartKind.Bar) : null;
        }

        return named is null || named == Read(given) ? given : EnumCode.Of(named.Value);
    }

    private static bool AsksForOne(QuestionText words) =>
        Clear.Any(phrase => words.PlacesOf(phrase.Words).Any(place => !IsDenied(words, place)));

    private static bool IsDenied(QuestionText words, int place)
    {
        var before = place - 1;
        while (before >= 0 && Between.Contains(words[before]))
        {
            before--;
        }

        return before >= 0 && (words.IsNegation(before) || Denying.Contains(words[before]));
    }

    /// <summary>The words without "-nya": "grafiknya" asks for a chart too.</summary>
    private static QuestionText Read(string text, out int changedAt)
    {
        var words = new QuestionText(string.Join(' ', new QuestionText(text).Words.Select(MessageWords.WithoutSuffix)));
        changedAt = Enumerable.Range(0, words.Length).LastOrDefault(index => ChangesTo.Contains(words[index]), -1);
        return words;
    }

    private static Phrase[] Phrases(ChartKind kind, IEnumerable<string> texts) => [.. texts.Select(text => new Phrase(kind, text, new QuestionText(text)))];

    private sealed record Phrase(ChartKind Kind, string Text, QuestionText Words);
}
