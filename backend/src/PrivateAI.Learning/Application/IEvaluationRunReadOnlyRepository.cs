using PrivateAI.Learning.Domain;

namespace PrivateAI.Learning.Application;

/// <summary>Reads runs to be shown. A run without results, because all its test questions were deleted, is left out. Implemented in PrivateAI.Infrastructure.</summary>
public interface IEvaluationRunReadOnlyRepository
{
    /// <summary>Latest first.</summary>
    Task<IReadOnlyList<RunSummary>> ListAsync(int limit, CancellationToken cancellationToken);

    /// <summary>One run with its answers, in the order they were asked; <c>null</c> when there is no such run.</summary>
    Task<RunDetails?> GetAsync(int number, CancellationToken cancellationToken);
}

/// <param name="Right">Right answers, over all rounds.</param>
/// <param name="Asked">All answers.</param>
public sealed record RunSummary(
    int Number, DateTimeOffset StartedAt, TimeSpan Duration, int Rounds, string Model, double? Temperature, RunVersions Versions, int Right, int Asked);

public sealed record RunDetails(
    int Number, DateTimeOffset StartedAt, int Rounds, string Model, double? Temperature, RunVersions Versions, IReadOnlyList<RunAnswer> Answers);

/// <summary>One answer, with the question as it is written.</summary>
public sealed record RunAnswer(Guid TestQuestionId, string Question, string? Before, int Round, string? Answer, IReadOnlyList<Mistake> Mistakes);
