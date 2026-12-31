using Microsoft.EntityFrameworkCore;
using PrivateAI.Learning.Application;

namespace PrivateAI.Infrastructure.Persistence;

/// <summary><see cref="ITestQuestionReadOnlyRepository"/> on PostgreSQL via EF Core.</summary>
internal sealed class TestQuestionReadOnlyRepository(ChatDbContext db) : ITestQuestionReadOnlyRepository
{
    public async Task<IReadOnlyList<TestQuestionDetails>> ListAsync(int limit, CancellationToken cancellationToken)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(limit);

        var questions = await db.TestQuestions.AsNoTracking()
            .OrderByDescending(question => question.CreatedAt)
            .ThenByDescending(question => question.Id)
            .Take(limit)
            .ToListAsync(cancellationToken);
        var results = await LastResultsAsync([.. questions.Select(question => question.Id)], cancellationToken);
        return
        [
            .. questions.Select(question => new TestQuestionDetails(
                question.Id,
                question.Question,
                question.Before,
                question.Source.Value,
                question.MustBeNotFound,
                question.MustSay,
                question.MustNotSay,
                question.CreatedAt,
                results.GetValueOrDefault(question.Id))),
        ];
    }

    /// <summary>By question, what the latest run it was asked in says about it.</summary>
    private async Task<Dictionary<Guid, TestQuestionResult>> LastResultsAsync(List<Guid> questions, CancellationToken cancellationToken)
    {
        var rows = await (
                from run in db.EvaluationRuns.AsNoTracking()
                from result in run.Results
                where questions.Contains(result.TestQuestionId)
                    && run.Number == db.EvaluationRuns
                        .Where(other => other.Results.Any(asked => asked.TestQuestionId == result.TestQuestionId))
                        .Max(other => other.Number)
                select new { run.Number, run.StartedAt, Result = result })
            .ToListAsync(cancellationToken);
        return rows.GroupBy(row => row.Result.TestQuestionId).ToDictionary(group => group.Key, group =>
        {
            var answers = group.OrderBy(row => row.Result.Round).ToList();
            var shown = (answers.FindLast(row => !row.Result.IsRight) ?? answers[^1]).Result;
            return new TestQuestionResult(
                answers[0].Number, answers[0].StartedAt, answers.Count(row => row.Result.IsRight), answers.Count, shown.Mistakes, shown.Answer);
        });
    }
}
