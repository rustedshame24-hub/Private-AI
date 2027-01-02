using System.Globalization;
using PrivateAI.SharedKernel.Charts;
using PrivateAI.SharedKernel.Questions;
using PrivateAI.SharedKernel.Tools;
using PrivateAI.Sources.Querying;

namespace PrivateAI.Sources.Connectors;

/// <summary>The arguments of a call after they were held against the question.</summary>
/// <param name="Arguments">What the remote system is asked, in its own values; what the model left blank is not in it.</param>
/// <param name="LeftOut">The arguments the question does not say anything about, by name.</param>
/// <param name="Refusal">
/// Why the system must not be asked, for the model to tell the user: a word nobody can translate, with the choices there are.
/// </param>
internal sealed record CheckedArguments(IReadOnlyDictionary<string, string> Arguments, IReadOnlyList<string> LeftOut, string? Refusal);

/// <summary>
/// Turns what the model filled in, in the user's words, into what the remote system expects (ADR-0027). The question decides:
/// a value that is not in it is left out, a value it names in full is filled in when the model missed it, and a word that no
/// list knows is told to the user instead of being dropped without a word.
/// </summary>
/// <remarks>
/// Measured with llama3.1:8b while it wrote the system's values itself: "minggu depan" became all of January (3 of 3), "yang
/// menunggu suku cadang" also got a priority and a type, and "yang belum selesai" became one of the three statuses that are
/// not done (6 of 6), which the user could not see. Writing the user's words instead, it left out the type of "breakdown apa
/// saja yang pernah terjadi di M-06?" (3 of 3), and the answer was every work order of that machine.
/// </remarks>
internal sealed class ArgumentCheck
{
    private const string DateFormat = "yyyy-MM-dd";
    private const string AskAgain = "Nothing was looked up. Tell the user this in the language of their message, name the choices, and ask which one is meant; do not guess.";

    private readonly ActiveTool _tool;
    private readonly AskedQuestion _question;
    private readonly RunNotes _run;
    private readonly QuestionText _text;
    private readonly Dictionary<string, string> _given;
    private readonly Dictionary<string, WordMentions> _mentions;

    private readonly Dictionary<string, string> _arguments = new(StringComparer.Ordinal);
    private readonly List<string> _leftOut = [];
    private readonly List<string> _refusals = [];

    private ArgumentCheck(ActiveTool tool, IReadOnlyDictionary<string, string> given, AskedQuestion question, RunNotes run)
    {
        _tool = tool;
        _question = question;
        _run = run;
        _text = new QuestionText(question.Text);
        _given = given.Where(argument => !IsNothing(tool, argument.Key, argument.Value)).ToDictionary(argument => argument.Key, argument => argument.Value.Trim(), StringComparer.Ordinal);
        _mentions = tool.Settings.Words.ToDictionary(list => list.Key, list => WordMentions.Find(list.Value, _text), StringComparer.Ordinal);
    }

    /// <param name="run">Gets what was decided, for the log.</param>
    public static CheckedArguments Check(
        ActiveTool tool, IReadOnlyDictionary<string, string> given, AskedQuestion question, RunNotes? run = null)
    {
        ArgumentNullException.ThrowIfNull(tool);
        ArgumentNullException.ThrowIfNull(given);
        ArgumentNullException.ThrowIfNull(question);

        var check = new ArgumentCheck(tool, given, question, run ?? new RunNotes());
        check.ReadPeriod();
        foreach (var (name, list) in tool.Settings.Words)
        {
            check.ReadWords(name, list);
        }

        check.PassOnTheOthers();
        check.ReadChart();
        return new CheckedArguments(
            check._arguments, check._leftOut, check._refusals.Count > 0 ? $"{string.Join(" ", check._refusals)} {AskAgain}" : null);
    }

    private void ReadWords(string name, ConnectorWordList list)
    {
        var mentioned = _mentions[name];
        if (mentioned.Denied.Count > 0)
        {
            // Also when the model left the argument out: the answer would then hold what the user does not want to see.
            Refuse(ToolDecisionCode.ExceptionRefused, name, $"The system cannot leave out a {list.Label}. {Choices(list, list.Values.Except(mentioned.Denied))}");
            return;
        }

        if (!_given.TryGetValue(name, out var given))
        {
            // Only what is named in full: a part of a name or two values are not clear enough without the model.
            if (mentioned is { InFull: true, Values: [var missed] })
            {
                _arguments[name] = missed.Value;
                _run.Decided(ToolDecisionCode.FilledIn, name);
            }

            return;
        }

        if (mentioned.Values is [var only])
        {
            _arguments[name] = only.Value;
        }
        else if (mentioned.Values.Count > 1)
        {
            ReadOneOfSeveral(name, list, given, mentioned);
        }
        else
        {
            ReadUnmentioned(name, list, given);
        }
    }

    /// <summary>The question names several values, "M-01 dan M-02": the model may ask for one of them in each call.</summary>
    private void ReadOneOfSeveral(string name, ConnectorWordList list, string given, WordMentions mentioned)
    {
        if (mentioned.InFull && WordMentions.Find(list, new QuestionText(given)).Values is [var one] && mentioned.Values.Contains(one))
        {
            _arguments[name] = one.Value;
        }
        else
        {
            Refuse(ToolDecisionCode.SeveralValues, name, $"More than one {list.Label} fits the question. {Choices(list, mentioned.Values)}");
        }
    }

    private void ReadUnmentioned(string name, ConnectorWordList list, string given)
    {
        var words = new QuestionText(given);
        var isInQuestion = _text.Holds(words);
        if (isInQuestion && words.IsCode)
        {
            // A code the user wrote that the list does not have yet: the system knows whether it exists.
            _arguments[name] = given;
        }
        else if (!isInQuestion && IsRequired(name) && WordMentions.Find(list, words).Values is [var one])
        {
            _arguments[name] = one.Value;
        }
        else if (IsRequired(name) || (isInQuestion && !list.IsYesOrNo && MayNameAValue(words)))
        {
            Refuse(ToolDecisionCode.UnknownValue, name, $"There is no {list.Label} '{given}'. {Choices(list, list.Values)}");
        }
        else if (!list.IsYesOrNo && HasUnexplainedDenial())
        {
            // "Belum beres": the model picked a value for words the list does not know, and nobody can see that it guessed.
            Refuse(ToolDecisionCode.UnknownValue, name, $"The question does not name a {list.Label} the system knows. {Choices(list, list.Values)}");
        }
        else
        {
            _leftOut.Add(name);
        }
    }

    /// <summary>
    /// Whether there is a word in it that is not about something else already. For "jumlah work order per status" the model also
    /// filled in status="status", and refusing that would leave a clear question without an answer.
    /// </summary>
    private bool MayNameAValue(QuestionText given)
    {
        var known = _mentions.Values.SelectMany(mentioned => mentioned.Covered).Select(index => _text[index])
            .Concat(_tool.Settings.Words.Values.SelectMany(list => new QuestionText(list.Label).Words))
            .ToHashSet(StringComparer.Ordinal);
        return given.Words.Any(word =>
            !known.Contains(word) && !QuestionText.NamesNothing(word) && !PeriodMentions.Find(word, _question.Today, past: true).NamesTime);
    }

    private bool HasUnexplainedDenial()
    {
        var explained = _mentions.Values.SelectMany(mentioned => mentioned.Covered).ToHashSet();
        return Enumerable.Range(0, _text.Length).Any(index => _text.IsNegation(index) && !explained.Contains(index));
    }

    /// <summary>One period in the user's words becomes the system's two dates, worked out by code.</summary>
    private void ReadPeriod()
    {
        if (_tool.Settings.Period is not { } period)
        {
            return;
        }

        if (GivenPeriod(period) is not { } given)
        {
            return;
        }

        var past = period.Month == MonthWithoutYear.Last;
        var mentioned = PeriodMentions.Find(_question.Text, _question.Today, past);
        if (!mentioned.NamesTime)
        {
            _leftOut.Add(ConnectorToolbox.PeriodArgument);
            return;
        }

        var written = PeriodReader.Read(given, _question.Today, past);
        (DateOnly First, DateOnly Last)? asked = mentioned.Periods switch
        {
            [var only] => only,
            // "Sejak Oktober": the code cannot tell, but the model may have worked out the dates.
            [] when given.Split(' ').Any(PeriodReader.IsDate) => written,
            _ when written is { } one && mentioned.Periods.Contains(one) => one,
            _ => null,
        };
        if (asked is not { } days)
        {
            Refuse(
                ToolDecisionCode.UnreadableValue,
                ConnectorToolbox.PeriodArgument,
                $"The period '{given}' is not clear. Ask the user to write one month (\"November {_question.Today.Year}\"), one date, " +
                $"or two dates (\"1 sampai 5 November {_question.Today.Year}\").");
            return;
        }

        _run.Period = days;
        _arguments[period.From] = days.First.ToString(DateFormat, CultureInfo.InvariantCulture);
        _arguments[period.To] = days.Last.ToString(DateFormat, CultureInfo.InvariantCulture);
    }

    /// <summary>What the model wrote for the period, also when it filled in the two dates the tool's description still names.</summary>
    private string? GivenPeriod(ConnectorPeriod period)
    {
        if (_given.TryGetValue(ConnectorToolbox.PeriodArgument, out var given))
        {
            return given;
        }

        var dates = new[] { period.From, period.To }.Select(name => _given.GetValueOrDefault(name)).OfType<string>().Distinct().ToList();
        return dates.Count > 0 ? string.Join(" sampai ", dates) : null;
    }

    /// <summary>What no list or period is about goes on as the model wrote it.</summary>
    private void PassOnTheOthers()
    {
        var period = _tool.Settings.Period;
        foreach (var (name, value) in _given)
        {
            var isRead = _tool.Settings.Words.ContainsKey(name)
                || (period is not null && (name == ConnectorToolbox.PeriodArgument || name == period.From || name == period.To));
            if (isRead)
            {
                continue;
            }

            if (name == ConnectorToolbox.ChartArgument && !ConnectorToolbox.HasOwnChartArgument(_tool))
            {
                continue;
            }

            _arguments[name] = value;
        }
    }

    /// <summary>A chart only when the question asks for one, and then of the kind it names.</summary>
    private void ReadChart()
    {
        const string Name = ConnectorToolbox.ChartArgument;
        if (ConnectorToolbox.HasOwnChartArgument(_tool))
        {
            return;
        }

        var given = _given.GetValueOrDefault(Name);
        if (ChartWords.In(_question.Text) is null)
        {
            if (given is not null)
            {
                _leftOut.Add(Name);
            }

            return;
        }

        // A tool without a chart says so when the model asks it for one; it is not asked for one it cannot draw.
        var asked = given is null && _tool.Settings.Chart is null ? null : ChartWords.Asked(_question.Text, given);
        if (asked is null)
        {
            return;
        }

        _arguments[Name] = asked;
        if (asked != given)
        {
            _run.Decided(ToolDecisionCode.FilledIn, Name);
        }
    }

    private void Refuse(ToolDecisionCode why, string name, string told)
    {
        _run.Decided(why, name);
        _refusals.Add(told);
    }

    private bool IsRequired(string name) => _tool.Parameters.Any(parameter => parameter.Name == name && parameter.Required);

    /// <summary>Blank or a placeholder; also "false" for a yes-or-no filter whose list only says when it is on.</summary>
    private static bool IsNothing(ActiveTool tool, string name, string value) =>
        (ToolParameters.IsNothing(value) && !tool.Parameters.Any(parameter => parameter.Name == name && parameter.AllowedValues.Contains(value.Trim(), StringComparer.OrdinalIgnoreCase)))
        || (tool.Settings.Words.TryGetValue(name, out var list)
            && string.Equals(value.Trim(), bool.FalseString, StringComparison.OrdinalIgnoreCase)
            && list.Values.All(known => !string.Equals(known.Value, bool.FalseString, StringComparison.OrdinalIgnoreCase)));

    private static string Choices(ConnectorWordList list, IEnumerable<KnownValue> values)
    {
        var choices = values.ToList();
        return $"The choices are: {string.Join(", ", (choices.Count > 0 ? choices : list.Values).Select(Shown))}.";
    }

    // A code is shown with its name; another value by what users call it, as "waiting_parts" says nothing to them.
    private static string Shown(KnownValue known) => (known.Words, known.Value.Any(char.IsDigit)) switch
    {
        ([], _) => known.Value,
        ([var word, ..], true) => $"{known.Value} ({word})",
        ([var word, ..], false) => word,
    };
}
