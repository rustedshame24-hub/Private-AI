using Microsoft.EntityFrameworkCore;
using PrivateAI.Learning.Application;

namespace PrivateAI.Infrastructure.Persistence;

/// <summary><see cref="IEvaluationRunReadOnlyRepository"/> on PostgreSQL via EF Core.</summary>
internal sealed class EvaluationRunReadOnlyRepository(ChatDbContext db) : IEvaluationRunReadOnlyRepository
{
    public async Task<IReadOnlyList<RunSummary>> ListAsync(int limit, CancellationToken cancellationToken)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(limit);

        return await db.EvaluationRuns.AsNoTracking()
            .Where(run => run.Results.Any())
            .OrderByDescending(run => run.Number)
            .Take(limit)
            .Select(run => new RunSummary(
                run.Number,
                run.StartedAt,
                run.Duration,
                run.Rounds,
                run.Model,
                run.Temperature,
                run.Versions,
                run.Results.Count(result => result.IsRight),
                run.Results.Count))
            .ToListAsync(cancellationToken);
    }

    public async Task<RunDetails?> GetAsync(int number, CancellationToken cancellationToken)
    {
        var run = await db.EvaluationRuns.AsNoTracking()
            .Include(run => run.Results)
            .SingleOrDefaultAsync(run => run.Number == number && run.Results.Any(), cancellationToken);
        if (run is null)
        {
            return null;
        }

        var ids = run.Results.Select(result => result.TestQuestionId).Distinct().ToList();
        var questions = await db.TestQuestions.AsNoTracking()
            .Where(question => ids.Contains(question.Id))
            .ToDictionaryAsync(question => question.Id, cancellationToken);
        return new RunDetails(
            run.Number,
            run.StartedAt,
            run.Rounds,
            run.Model,
            run.Temperature,
            run.Versions,
            [
                .. from result in run.Results
                   where questions.ContainsKey(result.TestQuestionId) // one deleted between the two reads
                   let question = questions[result.TestQuestionId]
                   orderby question.CreatedAt, question.Id, result.Round
                   select new RunAnswer(question.Id, question.Question, question.Before, result.Round, result.Answer, result.Mistakes),
            ]);
    }
}
