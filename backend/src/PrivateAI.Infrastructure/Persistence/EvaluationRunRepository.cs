using PrivateAI.Learning.Application;
using PrivateAI.Learning.Domain;

namespace PrivateAI.Infrastructure.Persistence;

/// <summary><see cref="IEvaluationRunRepository"/> on PostgreSQL via EF Core.</summary>
internal sealed class EvaluationRunRepository(ChatDbContext db) : IEvaluationRunRepository
{
    public void Add(EvaluationRun run) => db.EvaluationRuns.Add(run);
}
