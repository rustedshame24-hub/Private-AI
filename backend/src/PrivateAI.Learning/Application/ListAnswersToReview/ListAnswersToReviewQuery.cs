using Mediator;
using PrivateAI.Learning.Domain;
using PrivateAI.SharedKernel.Messaging;

namespace PrivateAI.Learning.Application.ListAnswersToReview;

/// <summary>Which answers are still to be looked at? Latest question first.</summary>
/// <param name="Reason">Only those with this <see cref="ReviewReason"/>, as the API writes it, such as "ratedWrong"; <c>null</c> for all.</param>
/// <param name="Limit">Most answers to return; <c>null</c> for <see cref="ListLimit.Default"/>.</param>
public sealed record ListAnswersToReviewQuery(string? Reason, int? Limit) : IQuery<Validated<AnswersToReview>>;

/// <param name="Answers">Those to look at.</param>
/// <param name="CheckMarks">How often the mark "needs a check" was mistaken so far, over all answers.</param>
public sealed record AnswersToReview(IReadOnlyList<AnswerToReview> Answers, CheckMarkTally CheckMarks);
