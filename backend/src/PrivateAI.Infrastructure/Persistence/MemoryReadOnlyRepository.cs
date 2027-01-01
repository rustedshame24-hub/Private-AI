using Microsoft.EntityFrameworkCore;
using PrivateAI.Memory.Application;

namespace PrivateAI.Infrastructure.Persistence;

/// <summary><see cref="IMemoryReadOnlyRepository"/> on PostgreSQL via EF Core. Nothing is tracked, and the vectors are not read.</summary>
internal sealed class MemoryReadOnlyRepository(ChatDbContext db) : IMemoryReadOnlyRepository
{
    public async Task<bool> IsOnAsync(CancellationToken cancellationToken) =>
        !await db.MemorySettings.AnyAsync(settings => !settings.IsOn, cancellationToken);

    public async Task<IReadOnlyList<SavedNote>> ListNotesAsync(CancellationToken cancellationToken) =>
        await db.MemoryNotes
            .AsNoTracking()
            .OrderByDescending(note => note.ChangedAt)
            .ThenByDescending(note => note.Id)
            .Select(note => new SavedNote(note.Id, note.Text, note.Kind, note.ValidUntil, note.ConversationId, note.CreatedAt, note.ChangedAt))
            .ToListAsync(cancellationToken);
}
