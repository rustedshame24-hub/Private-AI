using PrivateAI.Learning.Domain;
using PrivateAI.SharedKernel.Identity;

namespace PrivateAI.Learning.Application;

internal static class ReviewDecisions
{
    /// <summary>Decides about an answer, in place of an earlier decision when there is one. The caller saves it.</summary>
    public static async Task DecideAsync(
        this IAnswerReviewRepository reviews,
        Guid questionId,
        ReviewDecision decision,
        ICurrentUser reviewer,
        DateTimeOffset now,
        CancellationToken cancellationToken)
    {
        if (await reviews.GetAsync(questionId, cancellationToken) is { } review)
        {
            review.DecideAgain(decision, reviewer, now);
        }
        else
        {
            reviews.Add(AnswerReview.Of(questionId, decision, reviewer, now));
        }
    }
}
