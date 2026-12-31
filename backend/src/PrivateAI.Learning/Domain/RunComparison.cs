namespace PrivateAI.Learning.Domain;

/// <summary>The score of a run, whether its questions come from the database or are those of a quality test.</summary>
/// <param name="Name">What a person calls it: "run 7", or the name of a file.</param>
/// <param name="Setup">What it was answered with, by name, such as "model"; in the order to show it.</param>
/// <param name="Questions">Every question once, however often it was asked.</param>
public sealed record ScoredRun(
    string Name, DateTimeOffset StartedAt, IReadOnlyDictionary<string, string> Setup, IReadOnlyList<ScoredQuestion> Questions)
{
    public int Right => Questions.Sum(question => question.Right);

    public int Asked => Questions.Sum(question => question.Asked);
}

/// <param name="Key">The same in every run for the same question.</param>
/// <param name="Text">What was asked, to be read.</param>
/// <param name="Right">How often the answer was right.</param>
/// <param name="Asked">How often it was asked.</param>
/// <param name="Mistakes">What was wrong in the last wrong answer, in words; empty when none was.</param>
/// <param name="Answer">That answer, or the last one when all were right; <c>null</c> when there is none.</param>
public sealed record ScoredQuestion(string Key, string Text, int Right, int Asked, IReadOnlyList<string> Mistakes, string? Answer);

/// <summary>What changed between two runs, by question: a few questions are too few for a score to say it.</summary>
/// <param name="Differences">What the second was answered with that the first was not.</param>
/// <param name="Better">Right more often in the second.</param>
/// <param name="Worse">Right less often in the second.</param>
/// <param name="StillWrong">As often wrong as before.</param>
/// <param name="StillRight">Always right in both.</param>
/// <param name="OnlyInFirst">Not asked in the second.</param>
/// <param name="OnlyInSecond">Not asked in the first.</param>
public sealed record RunComparison(
    IReadOnlyList<SetupDifference> Differences,
    IReadOnlyList<QuestionPair> Better,
    IReadOnlyList<QuestionPair> Worse,
    IReadOnlyList<QuestionPair> StillWrong,
    IReadOnlyList<QuestionPair> StillRight,
    IReadOnlyList<ScoredQuestion> OnlyInFirst,
    IReadOnlyList<ScoredQuestion> OnlyInSecond)
{
    private const string None = "-";

    public static RunComparison Of(ScoredRun first, ScoredRun second)
    {
        ArgumentNullException.ThrowIfNull(first);
        ArgumentNullException.ThrowIfNull(second);

        var before = first.Questions.ToDictionary(question => question.Key, StringComparer.Ordinal);
        var after = second.Questions.ToDictionary(question => question.Key, StringComparer.Ordinal);
        var pairs = second.Questions
            .Where(question => before.ContainsKey(question.Key))
            .Select(question => new QuestionPair(before[question.Key], question))
            .ToLookup(pair => pair.Change);
        return new RunComparison(
            [
                .. first.Setup.Keys.Union(second.Setup.Keys, StringComparer.Ordinal)
                    .Select(name => new SetupDifference(name, first.Setup.GetValueOrDefault(name, None), second.Setup.GetValueOrDefault(name, None)))
                    .Where(difference => difference.First != difference.Second),
            ],
            [.. pairs[1]],
            [.. pairs[-1]],
            [.. pairs[0].Where(pair => pair.Second.Right < pair.Second.Asked)],
            [.. pairs[0].Where(pair => pair.Second.Right == pair.Second.Asked)],
            [.. first.Questions.Where(question => !after.ContainsKey(question.Key))],
            [.. second.Questions.Where(question => !before.ContainsKey(question.Key))]);
    }
}

public sealed record SetupDifference(string Name, string First, string Second);

/// <summary>One question in both runs.</summary>
public sealed record QuestionPair(ScoredQuestion First, ScoredQuestion Second)
{
    /// <summary>1 when it is right more often now, -1 when less; by share, as the runs may have asked it a different number of times.</summary>
    internal int Change => (Second.Right * First.Asked).CompareTo(First.Right * Second.Asked);
}
