namespace PrivateAI.Learning.Application;

/// <summary>Saves what a command changed through <see cref="IAnswerReviewRepository"/>, as one transaction. Implemented in PrivateAI.Infrastructure.</summary>
public interface ILearningUnitOfWork
{
    Task SaveChangesAsync(CancellationToken cancellationToken);
}
