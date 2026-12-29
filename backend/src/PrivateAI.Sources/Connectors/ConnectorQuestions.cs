using PrivateAI.SharedKernel.Chat;
using PrivateAI.Sources.Querying;

namespace PrivateAI.Sources.Connectors;

/// <summary>
/// Tells follow-ups about the data of a connected system from new questions, by the words of its connector file.
/// </summary>
/// <remarks>
/// What cannot be told is <see cref="QuestionRelation.Unclear"/>, and a word nobody knows counts as a condition: the user is
/// then asked once too often, which they see, while a condition that is carried along or dropped by mistake goes unnoticed.
/// </remarks>
internal sealed class ConnectorQuestions : IQuestionReader
{
    private static readonly char[] QuestionEnds = [' ', '?', '.', '!', '\r', '\n'];

    private readonly ConnectorQuestionWords _words;
    private readonly IReadOnlyList<QuestionText> _data;
    private readonly IReadOnlyList<QuestionText> _fields;
    private readonly HashSet<string> _everyone;

    public ConnectorQuestions(ConnectorQuestionWords words)
    {
        ArgumentNullException.ThrowIfNull(words);

        _words = words;
        _data = Phrases(words.Data);
        _fields = Phrases(words.Fields);
        _everyone = new HashSet<string>(words.AboutEveryone.Select(word => word.ToLowerInvariant()), StringComparer.Ordinal);
    }

    public bool NamesData(string message) => NamesData(new QuestionText(message));

    public bool AsksForHelp(string message) => HelpQuestion.Is(message);

    public QuestionRelation Relate(string message, string earlier, DateOnly today)
    {
        ArgumentNullException.ThrowIfNull(message);
        ArgumentNullException.ThrowIfNull(earlier);

        if (AsksForHelp(message))
        {
            return QuestionRelation.New;
        }

        var text = new QuestionText(message);
        var period = PeriodsIn(message, today);
        if (GoesOn(text, period))
        {
            return QuestionRelation.FollowUp;
        }

        var before = PeriodsIn(earlier, today);
        if (_words.NeedsPeriod && !NamesTime(message, period) && before is { NamesTime: true, Phrases.Count: 0 })
        {
            // Only the model can bring along a period the code cannot read, such as "sejak Oktober".
            return QuestionRelation.FollowUp;
        }

        return period.NamesTime || NamesData(text) || !HasCondition(before.Rest, IsAboutEveryone(text)) ? QuestionRelation.New : QuestionRelation.Unclear;
    }

    public string AsNewQuestion(string message, string earlier, DateOnly today)
    {
        ArgumentNullException.ThrowIfNull(message);
        ArgumentNullException.ThrowIfNull(earlier);

        if (!_words.NeedsPeriod || AsksForHelp(message) || NamesTime(message, PeriodsIn(message, today)))
        {
            return message;
        }

        var period = PeriodsIn(earlier, today).Phrases;
        if (period.Count == 0)
        {
            return message;
        }

        var question = message.TrimEnd(QuestionEnds);
        return $"{question} {string.Join(" dan ", period)}{message[question.Length..].Trim()}";
    }

    public string AboutEverything(string message, string earlier, DateOnly today)
    {
        ArgumentNullException.ThrowIfNull(earlier);

        var question = AsNewQuestion(message, earlier, today).TrimEnd(QuestionEnds);
        return $"{question}, dari {_words.Everything ?? $"semua {DataNamedIn(earlier)}"}?";
    }

    private static IReadOnlyList<QuestionText> Phrases(IReadOnlyList<string> words) =>
        [.. words.Select(word => new QuestionText(word)).Where(word => word.Length > 0).OrderByDescending(word => word.Length)];

    private PeriodMentions PeriodsIn(string text, DateOnly today) => PeriodMentions.Find(text, today, past: !_words.LooksAhead);

    /// <summary>Whether the message says when, also with a day the code cannot work out: "tanggal 8".</summary>
    private static bool NamesTime(string message, PeriodMentions period) => period.NamesTime || FollowUpCheck.NamesDay(message);

    /// <summary>What users do who go on: start with "kalau", point back, or ask for nothing but another form, period or everything.</summary>
    private bool GoesOn(QuestionText message, PeriodMentions period) =>
        MessageWords.StartsAsContinuation(message)
        || MessageWords.PointsBack(message)
        || (!NamesData(message)
            && (MessageWords.WithSuffix(message).Any(word => MessageWords.IsForm(word) || EndsData(word))
                || SaysNothingOfItsOwn(new QuestionText(period.Rest), period.NamesTime)));

    /// <summary>"Siapa saja?", "dalam chart pie", "semua rak", "bulan November?": what it is about was said before.</summary>
    private bool SaysNothingOfItsOwn(QuestionText rest, bool namesTime)
    {
        var known = new bool[rest.Length];
        for (var index = 0; index < rest.Length; index++)
        {
            known[index] |= MessageWords.SaysNothing(rest[index]);
            CoverGroup(rest, index, known);
        }

        return known.All(isKnown => isKnown) && (namesTime || rest.Words.Any(MessageWords.Asks));
    }

    /// <summary>
    /// Whether a question is about a part of the data: whether anything is left without the words for the data and its fields, and
    /// those that say nothing.
    /// </summary>
    /// <param name="aboutEveryone">The new message is about everyone, so a code of this one is not meant any more.</param>
    private bool HasCondition(string question, bool aboutEveryone)
    {
        var text = new QuestionText(question);
        var known = new bool[text.Length];
        foreach (var phrase in _data.Concat(_fields))
        {
            foreach (var start in text.PlacesOf(phrase))
            {
                known.AsSpan(start, phrase.Length).Fill(true);
            }
        }

        for (var index = 0; index < text.Length; index++)
        {
            known[index] |= MessageWords.SaysNothing(text[index]) || (aboutEveryone && text[index].Any(char.IsDigit) && text[index].Any(char.IsLetter));
            CoverGroup(text, index, known);
        }

        return known.Contains(false);
    }

    /// <summary>What comes after "per" or "semua" says how to count or that nothing is left out: "per rak", "semua pemasok".</summary>
    private void CoverGroup(QuestionText text, int index, bool[] known)
    {
        var isGrouping = MessageWords.IsGrouping(text[index]);
        if (index + 1 >= text.Length || (!isGrouping && !MessageWords.IsEverything(text[index])))
        {
            return;
        }

        // The longest field first: "per kelompok umur". One the file does not name can be counted by all the same.
        var length = _fields.FirstOrDefault(field => text.PlacesOf(field).Contains(index + 1))?.Length ?? (isGrouping ? 1 : 0);
        known.AsSpan(index + 1, length).Fill(true);
    }

    private bool IsAboutEveryone(QuestionText message) => message.Words.Any(_everyone.Contains);

    /// <summary>Not with "-nya" after it, which points at the data that was asked about before.</summary>
    private bool NamesData(QuestionText message) =>
        _data.Any(phrase => message.PlacesOf(phrase).Any(start => start + phrase.Length >= message.Length || message[start + phrase.Length] != MessageWords.Suffix))
        || _data.Any(phrase => phrase.Length == 1 && message.Words.Any(word => IsMistyped(word, phrase[0])));

    /// <summary>With the first letter right, as another word is often one letter away: "bekerja" and "pekerja".</summary>
    private static bool IsMistyped(string written, string word) => written != word && written[0] == word[0] && QuestionText.IsTypoOf(written, word);

    /// <summary>What the question calls the data, the longest first: "work order" and not "order"; "data" when it does not say.</summary>
    private string DataNamedIn(string question)
    {
        var text = new QuestionText(question);
        return _data.FirstOrDefault(text.Holds) is { } phrase ? string.Join(' ', phrase.Words) : "data";
    }

    private bool EndsData(string word) => _data.Any(phrase => phrase[phrase.Length - 1] == word);
}
