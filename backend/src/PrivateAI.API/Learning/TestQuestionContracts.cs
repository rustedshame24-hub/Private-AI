using PrivateAI.API.Description;
using PrivateAI.Learning.Application;
using PrivateAI.Learning.Domain;
using PrivateAI.SharedKernel.Messaging;

namespace PrivateAI.API.Learning;

/// <summary>Body of POST /api/test-questions.</summary>
/// <param name="QuestionId">The question whose answer was reviewed; it leaves the list of GET /api/reviews.</param>
/// <param name="Question">What will be asked. Write dates in full: what "last month" means changes.</param>
/// <param name="Before">What will be asked right before it, for a question that goes on from another; null when it stands on its own.</param>
/// <param name="Source">The id of the source the answer must come from (GET /api/sources).</param>
/// <param name="MustBeNotFound">True when the right answer is that nothing was found.</param>
/// <param name="MustSay">Words or numbers the answer must have, each as "4 jam/empat jam" for either. Empty with mustBeNotFound.</param>
/// <param name="MustNotSay">Words or numbers it may not have, written the same way.</param>
internal sealed record CreateTestQuestionRequest(
    Guid QuestionId,
    string? Question = null,
    string? Before = null,
    string? Source = null,
    bool MustBeNotFound = false,
    IReadOnlyList<string?>? MustSay = null,
    IReadOnlyList<string?>? MustNotSay = null);

/// <summary>Answer to POST /api/test-questions.</summary>
internal sealed record TestQuestionCreatedResponse(Guid Id);

/// <summary>A question that is asked again after a change, with what the right answer has.</summary>
/// <param name="Before">What is asked right before it; null when it stands on its own.</param>
/// <param name="Source">The id of the source the answer must come from.</param>
/// <param name="MustBeNotFound">True when the right answer is that nothing was found.</param>
/// <param name="MustSay">What the answer must have, each as "a/b" for either a or b.</param>
/// <param name="MustNotSay">What it may not have.</param>
/// <param name="LastResult">How it went in the latest evaluation; null when it was not asked yet.</param>
internal sealed record TestQuestionResponse(
    Guid Id,
    string Question,
    string? Before,
    string Source,
    bool MustBeNotFound,
    IReadOnlyList<string> MustSay,
    IReadOnlyList<string> MustNotSay,
    DateTimeOffset CreatedAt,
    TestQuestionResultResponse? LastResult)
{
    public static TestQuestionResponse From(TestQuestionDetails question) =>
        new(
            question.Id,
            question.Question,
            question.Before,
            question.Source,
            question.MustBeNotFound,
            question.MustSay,
            question.MustNotSay,
            question.CreatedAt,
            question.LastResult is { } result ? TestQuestionResultResponse.From(result) : null);
}

/// <param name="Run">The number of the evaluation, as the command "evaluate" shows it.</param>
/// <param name="Right">How often the answer was right.</param>
/// <param name="Asked">How often it was asked.</param>
/// <param name="Mistakes">What was wrong in the last wrong answer; empty when none was.</param>
/// <param name="Answer">That answer, or the last one when all were right; null when there is none.</param>
internal sealed record TestQuestionResultResponse(
    int Run, DateTimeOffset StartedAt, int Right, int Asked, IReadOnlyList<MistakeResponse> Mistakes, string? Answer)
{
    public static TestQuestionResultResponse From(TestQuestionResult result) =>
        new(
            result.Run,
            result.StartedAt,
            result.Right,
            result.Asked,
            [.. result.Mistakes.Select(mistake => new MistakeResponse(EnumCode.Of(mistake.Kind), mistake.Detail))],
            result.Answer);
}

/// <param name="Kind">wrongSource, missingWords, forbiddenWords, notFound, shouldBeNotFound, askedBack or noAnswer.</param>
/// <param name="Detail">The source, the words or the code it is about; null when the kind says it all.</param>
internal sealed record MistakeResponse([WordsOf<MistakeKind>] string Kind, string? Detail);
