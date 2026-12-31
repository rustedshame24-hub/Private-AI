using System.Globalization;
using System.Text;
using Mediator;
using Microsoft.Extensions.DependencyInjection;
using PrivateAI.API.Evaluating;
using PrivateAI.Chat.Contracts;
using PrivateAI.Learning.Domain;
using PrivateAI.TestSupport;

namespace PrivateAI.QualityTests;

/// <summary>
/// What a quality test found, per question. It is saved to a file in <see cref="RepositoryFolder.QualityResults"/>, and
/// <c>evaluate compare &lt;file&gt; &lt;file&gt;</c> says which questions a change to a prompt or a model made better or worse.
/// </summary>
/// <param name="test">Names the file; the same in every run of the test.</param>
internal sealed class QualityScores(string test)
{
    private readonly DateTimeOffset _startedAt = TimeProvider.System.GetUtcNow();
    private readonly List<Judged> _judged = [];
    private readonly List<string> _failures = [];

    private IReadOnlyDictionary<string, string> _setup = new Dictionary<string, string>();
    private int _round;
    private string? _answer;

    /// <summary>Every failed check, as "- question: problem".</summary>
    public IReadOnlyList<string> Failures => _failures;

    /// <summary>False when nothing was measured, for example because an id was mistyped.</summary>
    public bool HasQuestions => _judged.Count > 0;

    /// <summary>Asks the application what it answers with, so that a comparison can name what changed.</summary>
    public async Task ReadSetupAsync(IServiceProvider api)
    {
        await using var scope = api.CreateAsyncScope();
        var setup = await scope.ServiceProvider.GetRequiredService<ISender>().Send(new AnswerSetupQuery(), TestContext.Current.CancellationToken);
        _setup = new Dictionary<string, string>(Scores.Setup(setup))
        {
            ["thinking"] = QualityTestModel.Thinking,
            ["source"] = QualityTestModel.PickerChoosesSource ? "chosen by the picker" : "named in the request",
        };
    }

    /// <summary>All questions are asked again from here.</summary>
    public void StartRound() => _round++;

    /// <summary>The answer the checks that follow are about.</summary>
    public void Heard(string answer) => _answer = answer;

    /// <summary>A question with a check counts as asked; it is right when none of its checks failed in this round.</summary>
    public void Check(string question, bool passed, string problem)
    {
        var judged = _judged.Find(earlier => earlier.Question == question && earlier.Round == _round);
        if (judged is null)
        {
            judged = new Judged(question, _round, _answer);
            _judged.Add(judged);
        }

        if (!passed)
        {
            judged.Problems.Add(problem);
            _failures.Add($"- {question}: {problem}");
        }
    }

    /// <summary>Counts a question whose checks were made elsewhere.</summary>
    public void Add(string question, IEnumerable<string> problems, string? answer)
    {
        var judged = new Judged(question, _round, answer);
        judged.Problems.AddRange(problems);
        _judged.Add(judged);
        _failures.AddRange(judged.Problems.Select(problem => $"- {question}: {problem}"));
    }

    /// <summary>Adds the failed checks to the report, writes it, and saves the scores. To call before the test fails on them.</summary>
    public async Task ReportAsync(StringBuilder report)
    {
        report.AppendLine(CultureInfo.InvariantCulture, $"=== {_failures.Count} failed checks");
        _failures.ForEach(failure => report.AppendLine(failure));
        report.AppendLine(CultureInfo.InvariantCulture, $"=== Saved: {await SaveAsync()}");
        TestContext.Current.TestOutputHelper?.WriteLine(report.ToString());
    }

    /// <returns>The file.</returns>
    private async Task<string> SaveAsync()
    {
        var name = string.Create(CultureInfo.InvariantCulture, $"{test}-{_startedAt.ToLocalTime():yyyyMMdd-HHmmss}");
        var questions = _judged.GroupBy(judged => judged.Question, StringComparer.Ordinal).Select(rounds =>
        {
            var shown = rounds.LastOrDefault(round => round.Problems.Count > 0) ?? rounds.Last();
            return new ScoredQuestion(rounds.Key, rounds.Key, rounds.Count(round => round.Problems.Count == 0), rounds.Count(), shown.Problems, shown.Answer);
        });
        var path = Path.Combine(Directory.CreateDirectory(RepositoryFolder.QualityResults).FullName, $"{name}.json");
        await EvaluationFile.WriteAsync(new ScoredRun(name, _startedAt, _setup, [.. questions]), path, TestContext.Current.CancellationToken);
        return path;
    }

    private sealed record Judged(string Question, int Round, string? Answer)
    {
        public List<string> Problems { get; } = [];
    }
}
