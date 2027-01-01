using Microsoft.EntityFrameworkCore;
using PrivateAI.Memory.Application;
using PrivateAI.Memory.Domain;

namespace PrivateAI.Infrastructure.Persistence;

/// <summary><see cref="IMemorySettingsRepository"/> on PostgreSQL via EF Core.</summary>
internal sealed class MemorySettingsRepository(ChatDbContext db) : IMemorySettingsRepository
{
    public Task<MemorySettings?> GetAsync(CancellationToken cancellationToken) => db.MemorySettings.SingleOrDefaultAsync(cancellationToken);

    public void Add(MemorySettings settings) => db.MemorySettings.Add(settings);
}
