using Microsoft.EntityFrameworkCore;
using PrivateAI.Learning.Application;
using PrivateAI.Learning.Domain;

namespace PrivateAI.Infrastructure.Persistence;

/// <summary><see cref="ITestQuestionRepository"/> on PostgreSQL via EF Core.</summary>
internal sealed class TestQuestionRepository(ChatDbContext db) : ITestQuestionRepository
{
    public void Add(TestQuestion question) => db.TestQuestions.Add(question);

    public async Task<IReadOnlyList<TestQuestion>> ListAllAsync(CancellationToken cancellationToken) =>
        await db.TestQuestions.AsNoTracking().OrderBy(question => question.CreatedAt).ThenBy(question => question.Id).ToListAsync(cancellationToken);

    public async Task<bool> DeleteAsync(Guid id, CancellationToken cancellationToken) =>
        await db.TestQuestions.Where(question => question.Id == id).ExecuteDeleteAsync(cancellationToken) > 0;
}
