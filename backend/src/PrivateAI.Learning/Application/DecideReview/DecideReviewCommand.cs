using Mediator;
using PrivateAI.Learning.Domain;
using PrivateAI.SharedKernel.Messaging;

namespace PrivateAI.Learning.Application.DecideReview;

/// <summary>
/// Someone decides what to do with an answer they looked at, which takes it off the list. Answers <c>false</c> when there is no
/// such question, or no reason to look at it.
/// </summary>
/// <param name="QuestionId">The question that was answered.</param>
/// <param name="Decision">A <see cref="ReviewDecision"/> as the API writes it: "done" or "ignored".</param>
public sealed record DecideReviewCommand(Guid QuestionId, string? Decision) : ICommand<Validated<bool>>;
