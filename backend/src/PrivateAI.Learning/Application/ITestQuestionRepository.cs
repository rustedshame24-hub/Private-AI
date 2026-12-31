using PrivateAI.Learning.Domain;

namespace PrivateAI.Learning.Application;

/// <summary>Reads, adds and deletes test questions, for commands; <see cref="ILearningUnitOfWork"/> saves what was added. Implemented in PrivateAI.Infrastructure.</summary>
public interface ITestQuestionRepository
{
    /// <summary>Marks a question to be inserted by the next <see cref="ILearningUnitOfWork.SaveChangesAsync"/>.</summary>
    void Add(TestQuestion question);

    /// <summary>All of them, oldest first, to be asked.</summary>
    Task<IReadOnlyList<TestQuestion>> ListAllAsync(CancellationToken cancellationToken);

    /// <returns><c>false</c> when there is no such question.</returns>
    Task<bool> DeleteAsync(Guid id, CancellationToken cancellationToken);
}
