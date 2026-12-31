using System.Globalization;
using PrivateAI.Learning.Application;
using PrivateAI.Learning.Application.RunEvaluation;
using PrivateAI.Learning.Domain;

namespace PrivateAI.API.Evaluating;

/// <summary>What the <c>evaluate</c> command writes.</summary>
internal sealed class EvaluationReport(TextWriter output)
{
    private const int LongestAnswer = 300;
    private const string Below = "         ";

    public void Stopped(string why) => output.WriteLine(why.ReplaceLineEndings());

    public void NotConnected(string source, string? reason) =>
        output.WriteLine($"  note   {source} is not connected, so questions about it cannot be right. {reason}");

    public void Write(EvaluationUpdate update)
    {
        switch (update)
        {
            case EvaluationStarted { Questions: 0 }:
                output.WriteLine("There are no test questions yet. Make one of an answer on the page Tinjauan, with \"Jadikan soal uji\".");
                break;
            case EvaluationStarted started:
                output.WriteLine($"{started.Questions} test question(s), {started.Rounds} round(s)");
                WriteSetup(Scores.Setup(
                    started.Setup.Model,
                    started.Setup.Temperature,
                    new RunVersions(started.Setup.Prompts, started.Setup.Configuration, started.Setup.Fingerprint, started.Setup.Build)));
                output.WriteLine();
                break;
            case AnswerJudged { Question: var question, Result: var result }:
                output.WriteLine($"  {(result.IsRight ? "right" : "WRONG")}  {Scores.Asked(question.Question, question.Before)} ({Seconds(result.Duration)})");
                if (!result.IsRight)
                {
                    WriteWhatIsWrong(result.Mistakes.Select(Scores.Describe), result.Answer);
                }

                break;
            case EvaluationEnded { Number: { } number } ended:
                output.WriteLine();
                output.WriteLine($"Run {number}: {Score(ended.Right, ended.Asked)}. Compare it with an earlier one: {EvaluateRequest.Name} compare <run> {number}");
                break;
            case EvaluationEnded:
                output.WriteLine();
                output.WriteLine("No question got an answer, so nothing was saved.");
                break;
        }
    }

    public void Write(IReadOnlyList<RunSummary> runs)
    {
        if (runs.Count == 0)
        {
            output.WriteLine($"There are no runs yet. Start one with: {EvaluateRequest.Name}");
            return;
        }

        foreach (var run in runs)
        {
            output.WriteLine($"Run {run.Number}, {Date(run.StartedAt)}: {Score(run.Right, run.Asked)}{(run.Rounds > 1 ? $", {run.Rounds} rounds" : string.Empty)}");
            WriteSetup(Scores.Setup(run.Model, run.Temperature, run.Versions));
        }
    }

    public void Write(ScoredRun first, ScoredRun second, RunComparison comparison)
    {
        foreach (var run in new[] { first, second })
        {
            output.WriteLine($"{run.Name}, {Date(run.StartedAt)}: {Score(run.Right, run.Asked)}");
        }

        Heading("Answered with something else");
        if (comparison.Differences.Count == 0)
        {
            output.WriteLine("  nothing: what differs is chance, or the data behind the answers");
        }

        foreach (var (name, before, after) in comparison.Differences)
        {
            output.WriteLine($"  {name}: {before} -> {after}");
        }

        Write("Better", comparison.Better);
        Write("Worse", comparison.Worse);
        Write("Still wrong", comparison.StillWrong);
        Write($"Only in {first.Name}", comparison.OnlyInFirst);
        Write($"Only in {second.Name}", comparison.OnlyInSecond);
        output.WriteLine();
        output.WriteLine($"Right in both: {comparison.StillRight.Count}");
    }

    private void Write(string heading, IReadOnlyList<QuestionPair> pairs)
    {
        Heading($"{heading}: {pairs.Count}");
        foreach (var (before, after) in pairs)
        {
            output.WriteLine($"  {before.Right}/{before.Asked} -> {after.Right}/{after.Asked}  {after.Text}");
            if (after.Mistakes.Count > 0)
            {
                WriteWhatIsWrong(after.Mistakes, after.Answer);
            }
        }
    }

    private void Write(string heading, IReadOnlyList<ScoredQuestion> questions)
    {
        if (questions.Count == 0)
        {
            return;
        }

        Heading($"{heading}: {questions.Count}");
        foreach (var question in questions)
        {
            output.WriteLine($"  {question.Right}/{question.Asked}  {question.Text}");
        }
    }

    private void WriteSetup(IReadOnlyDictionary<string, string> setup) =>
        output.WriteLine($"  {string.Join(", ", setup.Select(part => $"{part.Key} {part.Value}"))}");

    private void WriteWhatIsWrong(IEnumerable<string> mistakes, string? answer)
    {
        foreach (var mistake in mistakes)
        {
            output.WriteLine($"{Below}{mistake}");
        }

        if (answer is not null)
        {
            var line = string.Join(' ', answer.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));
            output.WriteLine($"{Below}answer: {(line.Length > LongestAnswer ? $"{line[..LongestAnswer]}..." : line)}");
        }
    }

    private void Heading(string text)
    {
        output.WriteLine();
        output.WriteLine(text);
    }

    private static string Score(int right, int asked) => $"{right} of {asked} right";

    private static string Date(DateTimeOffset at) => at.ToLocalTime().ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture);

    private static string Seconds(TimeSpan duration) => string.Create(CultureInfo.InvariantCulture, $"{duration.TotalSeconds:F1} s");
}
