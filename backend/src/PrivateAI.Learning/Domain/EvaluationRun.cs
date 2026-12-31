using PrivateAI.Chat.Contracts;
using PrivateAI.SharedKernel.Identity;

namespace PrivateAI.Learning.Domain;

/// <summary>
/// Every test question asked once, or a few times, with what the application answers with at that moment. Two runs tell whether a
/// change made the answers better.
/// </summary>
public sealed class EvaluationRun
{
    /// <summary>More rounds take hours, and say little more.</summary>
    public const int MaxRounds = 10;

    private readonly List<EvaluationResult> _results = [];

    private EvaluationRun(Guid id, TenantId tenantId, DateTimeOffset startedAt, int rounds, string model, double? temperature)
    {
        Id = id;
        TenantId = tenantId;
        StartedAt = startedAt;
        Rounds = rounds;
        Model = model;
        Temperature = temperature;
    }

    public Guid Id { get; private set; }

    /// <summary>What a person calls it: 1, 2, 3; given by the database when it is saved.</summary>
    public int Number { get; private set; }

    public TenantId TenantId { get; private set; }

    public DateTimeOffset StartedAt { get; private set; }

    public TimeSpan Duration { get; private set; }

    /// <summary>How often every question was asked.</summary>
    public int Rounds { get; private set; }

    public string Model { get; private set; }

    /// <summary>How freely the model wrote; <c>null</c> for its own setting.</summary>
    public double? Temperature { get; private set; }

    public RunVersions Versions { get; private set; } = null!;

    public IReadOnlyList<EvaluationResult> Results => _results.AsReadOnly();

    /// <summary>Whether there is anything to compare. Without an answer the model was down, which says nothing about the application.</summary>
    public bool HasAnswers => _results.Exists(result => result.Answer is not null);

    public static EvaluationRun Start(AnswerSetup setup, int rounds, ICurrentUser user, DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(setup);
        ArgumentNullException.ThrowIfNull(user);
        ArgumentOutOfRangeException.ThrowIfLessThan(rounds, 1);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(rounds, MaxRounds);

        return new EvaluationRun(Guid.CreateVersion7(now), user.TenantId, now, rounds, setup.Model, setup.Temperature)
        {
            Versions = new RunVersions(setup.Prompts, setup.Configuration, setup.Fingerprint, setup.Build),
        };
    }

    /// <summary>Judges an answer and keeps it.</summary>
    /// <param name="duration">How long it took, with the question before it when there is one.</param>
    public EvaluationResult Judge(TestQuestion question, int round, AnswerGiven answer, TimeSpan duration)
    {
        ArgumentNullException.ThrowIfNull(question);
        ArgumentNullException.ThrowIfNull(answer);

        var result = new EvaluationResult(Id, question.Id, round, answer.Text, answer.Source, question.Judge(answer), duration);
        _results.Add(result);
        return result;
    }

    /// <param name="questions">The test questions there still are: one may be deleted while the others are being asked.</param>
    public void End(IReadOnlyCollection<Guid> questions, DateTimeOffset now)
    {
        _results.RemoveAll(result => !questions.Contains(result.TestQuestionId));
        Duration = now - StartedAt;
    }
}

/// <summary>What the answers were made with, apart from the model.</summary>
/// <param name="Prompts">Version of the prompts that come with the application.</param>
/// <param name="Configuration">The version the customer's folder gives itself.</param>
/// <param name="Fingerprint">Version of what is in that folder.</param>
/// <param name="Build">The commit the application was built from.</param>
public sealed record RunVersions(string Prompts, string Configuration, string Fingerprint, string Build);

/// <summary>One answer in a run. It is deleted with its test question, as it may repeat what a customer's system said.</summary>
public sealed class EvaluationResult
{
    internal EvaluationResult(
        Guid runId, Guid testQuestionId, int round, string? answer, string? source, IReadOnlyList<Mistake> mistakes, TimeSpan duration)
    {
        RunId = runId;
        TestQuestionId = testQuestionId;
        Round = round;
        Answer = answer;
        Source = source;
        Mistakes = mistakes;
        IsRight = mistakes.Count == 0;
        Duration = duration;
    }

    public Guid RunId { get; private set; }

    public Guid TestQuestionId { get; private set; }

    /// <summary>1 for the first time the question was asked in this run.</summary>
    public int Round { get; private set; }

    /// <summary>What the user would read, so that it shows when not the answer but the test question is wrong; <c>null</c> without one.</summary>
    public string? Answer { get; private set; }

    public string? Source { get; private set; }

    public IReadOnlyList<Mistake> Mistakes { get; private set; }

    public TimeSpan Duration { get; private set; }

    public bool IsRight { get; private set; }
}
