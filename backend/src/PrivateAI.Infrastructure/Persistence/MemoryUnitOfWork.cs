using PrivateAI.Memory.Application;

namespace PrivateAI.Infrastructure.Persistence;

/// <summary><see cref="IMemoryUnitOfWork"/> on the request's <see cref="ChatDbContext"/>, which the repositories share.</summary>
internal sealed class MemoryUnitOfWork(ChatDbContext db) : IMemoryUnitOfWork
{
    public Task SaveChangesAsync(CancellationToken cancellationToken) => db.SaveChangesAsync(cancellationToken);
}
