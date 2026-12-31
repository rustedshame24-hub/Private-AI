using PrivateAI.Learning.Application;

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
    string? Question,
    string? Before,
    string? Source,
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
internal sealed record TestQuestionResponse(
    Guid Id,
    string Question,
    string? Before,
    string Source,
    bool MustBeNotFound,
    IReadOnlyList<string> MustSay,
    IReadOnlyList<string> MustNotSay,
    DateTimeOffset CreatedAt)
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
            question.CreatedAt);
}
