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
        return
        [
            .. questions.Select(question => new TestQuestionDetails(
                question.Id, question.Question, question.Before, question.Source.Value, question.MustBeNotFound, question.MustSay, question.MustNotSay, question.CreatedAt)),
        ];
    }
}
