using Microsoft.EntityFrameworkCore;
using PrivateAI.Memory.Application;
using PrivateAI.Memory.Domain;

namespace PrivateAI.Infrastructure.Persistence;

/// <summary><see cref="INoteRepository"/> on PostgreSQL via EF Core.</summary>
internal sealed class NoteRepository(ChatDbContext db) : INoteRepository
{
    public async Task<IReadOnlyList<MemoryNote>> ListAsync(CancellationToken cancellationToken) =>
        await db.MemoryNotes.OrderBy(note => note.ChangedAt).ThenBy(note => note.Id).ToListAsync(cancellationToken);

    public Task<MemoryNote?> GetAsync(Guid id, CancellationToken cancellationToken) =>
        db.MemoryNotes.SingleOrDefaultAsync(note => note.Id == id, cancellationToken);

    public void Add(MemoryNote note) => db.MemoryNotes.Add(note);

    public async Task<bool> DeleteAsync(Guid id, CancellationToken cancellationToken) =>
        await db.MemoryNotes.Where(note => note.Id == id).ExecuteDeleteAsync(cancellationToken) > 0;

    public Task<int> DeleteAllAsync(CancellationToken cancellationToken) => db.MemoryNotes.ExecuteDeleteAsync(cancellationToken);
}
