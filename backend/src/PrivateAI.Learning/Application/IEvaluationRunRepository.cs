using PrivateAI.Learning.Domain;

namespace PrivateAI.Learning.Application;

/// <summary>Adds runs, for commands; <see cref="ILearningUnitOfWork"/> saves them. Implemented in PrivateAI.Infrastructure.</summary>
public interface IEvaluationRunRepository
{
    /// <summary>Marks a run to be inserted by the next <see cref="ILearningUnitOfWork.SaveChangesAsync"/>, which gives it its number.</summary>
    void Add(EvaluationRun run);
}
