using Mediator;

namespace PrivateAI.Learning.Application.GetAnswerToReview;

/// <summary>How was this question answered? <c>null</c> when there is no such question, or no reason to look at it.</summary>
public sealed record GetAnswerToReviewQuery(Guid QuestionId) : IQuery<AnswerWithTrace?>;
