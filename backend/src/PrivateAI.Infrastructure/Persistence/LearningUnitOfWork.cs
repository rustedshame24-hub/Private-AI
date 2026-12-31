using PrivateAI.Learning.Application;

namespace PrivateAI.Infrastructure.Persistence;

/// <summary><see cref="ILearningUnitOfWork"/> on the request's <see cref="ChatDbContext"/>, which the repositories share.</summary>
internal sealed class LearningUnitOfWork(ChatDbContext db) : ILearningUnitOfWork
{
    public Task SaveChangesAsync(CancellationToken cancellationToken) => db.SaveChangesAsync(cancellationToken);
}
