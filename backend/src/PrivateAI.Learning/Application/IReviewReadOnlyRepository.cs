using PrivateAI.Learning.Domain;

namespace PrivateAI.Learning.Application;

/// <summary>
/// Reads the answers there is a reason to look at. Implemented in PrivateAI.Infrastructure on the tables the Chat module fills, so
/// that there is no second copy to keep up to date. Like the conversations, they are only seen by their owner.
/// </summary>
/// <remarks>
/// There is a reason when the user rated the answer wrong, or when its trace has a problem and the user did not rate it right:
/// they know better than the code that marked it.
/// </remarks>
public interface IReviewReadOnlyRepository
{
    /// <summary>
    /// Those not decided yet, and those rated wrong after the decision; latest question first.
    /// </summary>
    /// <param name="reason">Only those with this reason; <c>null</c> for all.</param>
    /// <param name="limit">Most to return.</param>
    /// <param name="cancellationToken">Cancels the read.</param>
    Task<IReadOnlyList<AnswerToReview>> ListAsync(ReviewReason? reason, int limit, CancellationToken cancellationToken);

    /// <summary>One of them, decided or not; <c>null</c> when there is no such question, or no reason to look at it.</summary>
    Task<AnswerWithTrace?> GetAsync(Guid questionId, CancellationToken cancellationToken);

    Task<CheckMarkTally> TallyCheckMarksAsync(CancellationToken cancellationToken);
}
