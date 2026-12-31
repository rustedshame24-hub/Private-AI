using Mediator;
using PrivateAI.SharedKernel.Messaging;

namespace PrivateAI.Learning.Application.CreateTestQuestion;

/// <summary>
/// Someone makes a test question of an answer they looked at, which takes the answer off the list. Answers with the id of the new
/// question, or <c>null</c> when there is no such answer to look at.
/// </summary>
/// <param name="ReviewedQuestionId">The question whose answer was looked at. What is asked may be written differently.</param>
/// <param name="Question">What will be asked.</param>
/// <param name="Before">What will be asked right before it; blank when it stands on its own.</param>
/// <param name="Source">The id of the source the answer must come from.</param>
/// <param name="MustBeNotFound">Whether the right answer is that there is none.</param>
/// <param name="MustSay">What the answer must have, each as "a/b" for either a or b.</param>
/// <param name="MustNotSay">What it may not have.</param>
public sealed record CreateTestQuestionCommand(
    Guid ReviewedQuestionId,
    string? Question,
    string? Before,
    string? Source,
    bool MustBeNotFound,
    IReadOnlyList<string?>? MustSay,
    IReadOnlyList<string?>? MustNotSay) : ICommand<Validated<Guid?>>;
