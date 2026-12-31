using PrivateAI.Learning.Domain;

namespace PrivateAI.Learning.Application;

/// <summary>Loads and adds decisions, for commands; <see cref="ILearningUnitOfWork"/> saves them. Implemented in PrivateAI.Infrastructure.</summary>
public interface IAnswerReviewRepository
{
    /// <summary>What was decided about a question, or <c>null</c> when nothing was.</summary>
    Task<AnswerReview?> GetAsync(Guid questionId, CancellationToken cancellationToken);

    /// <summary>Marks a decision to be inserted by the next <see cref="ILearningUnitOfWork.SaveChangesAsync"/>.</summary>
    void Add(AnswerReview review);
}
