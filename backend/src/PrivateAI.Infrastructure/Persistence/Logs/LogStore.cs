using Microsoft.EntityFrameworkCore;

namespace PrivateAI.Infrastructure.Persistence.Logs;

/// <summary>Saves the rows of the diagnostic log in PostgreSQL.</summary>
internal sealed class LogStore(IDbContextFactory<LogsDbContext> contexts) : ILogStore
{
    public async Task SaveAsync(IReadOnlyList<LogEntry> entries, CancellationToken cancellationToken)
    {
        await using var db = await contexts.CreateDbContextAsync(cancellationToken);
        db.AddRange(entries);
        await db.SaveChangesAsync(cancellationToken);
    }
}
