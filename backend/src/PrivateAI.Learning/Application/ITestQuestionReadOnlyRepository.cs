using PrivateAI.Learning.Domain;

namespace PrivateAI.Learning.Application;

/// <summary>Reads test questions to be shown. Implemented in PrivateAI.Infrastructure. Everyone in a tenant sees the same ones, unlike the conversations they come from.</summary>
public interface ITestQuestionReadOnlyRepository
{
    /// <summary>Latest first.</summary>
    Task<IReadOnlyList<TestQuestionDetails>> ListAsync(int limit, CancellationToken cancellationToken);
}

/// <summary>A test question as it is shown.</summary>
/// <param name="Before">The question asked right before it; <c>null</c> when it stands on its own.</param>
/// <param name="Source">The id of the source the answer must come from.</param>
/// <param name="MustBeNotFound">Whether the right answer is that there is none.</param>
/// <param name="MustSay">What the answer must have, each as "a/b" for either a or b.</param>
/// <param name="MustNotSay">What it may not have.</param>
/// <param name="LastResult">How it went the last time it was asked; <c>null</c> when it was not asked yet.</param>
public sealed record TestQuestionDetails(
    Guid Id,
    string Question,
    string? Before,
    string Source,
    bool MustBeNotFound,
    IReadOnlyList<string> MustSay,
    IReadOnlyList<string> MustNotSay,
    DateTimeOffset CreatedAt,
    TestQuestionResult? LastResult);

/// <summary>How one test question went in one run.</summary>
/// <param name="Run">The number of the run.</param>
/// <param name="Right">How often the answer was right.</param>
/// <param name="Asked">How often it was asked: once per round.</param>
/// <param name="Mistakes">What was wrong in the last wrong answer; empty when none was.</param>
/// <param name="Answer">That answer, or the last one when all were right; <c>null</c> when there is none.</param>
public sealed record TestQuestionResult(int Run, DateTimeOffset StartedAt, int Right, int Asked, IReadOnlyList<Mistake> Mistakes, string? Answer);
