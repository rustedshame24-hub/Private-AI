using Microsoft.EntityFrameworkCore;
using PrivateAI.Knowledge.Application;
using PrivateAI.Knowledge.Domain;

namespace PrivateAI.Infrastructure.Persistence;

/// <summary>
/// <see cref="IKnowledgeDocumentRepository"/> on PostgreSQL via EF Core. Loaded documents are tracked, so their
/// changes are written when the unit of work saves.
/// </summary>
internal sealed class KnowledgeDocumentRepository(ChatDbContext db) : IKnowledgeDocumentRepository
{
    public Task<KnowledgeDocument?> GetAsync(Guid id, CancellationToken cancellationToken) =>
        db.KnowledgeDocuments.SingleOrDefaultAsync(document => document.Id == id, cancellationToken);

    public async Task<IReadOnlyList<Guid>> ListReadyOfEveryTenantAsync(CancellationToken cancellationToken) =>
        await OfEveryTenant()
            .Where(document => document.Status == DocumentStatus.Ready)
            .OrderBy(document => document.UploadedAt)
            .ThenBy(document => document.Id)
            .Select(document => document.Id)
            .ToListAsync(cancellationToken);

    public Task<KnowledgeDocument?> ReadOfAnyTenantAsync(Guid id, CancellationToken cancellationToken) =>
        OfEveryTenant().AsNoTracking().SingleOrDefaultAsync(document => document.Id == id, cancellationToken);

    public Task SetChunkCountAsync(Guid id, int chunkCount, CancellationToken cancellationToken) =>
        OfEveryTenant()
            .Where(document => document.Id == id)
            .ExecuteUpdateAsync(document => document.SetProperty(row => row.ChunkCount, chunkCount), cancellationToken);

    public Task<bool> ExistsAsync(Guid id, CancellationToken cancellationToken) =>
        db.KnowledgeDocuments.AnyAsync(document => document.Id == id, cancellationToken);

    public Task<KnowledgeDocumentSummary?> FindByContentHashAsync(string contentHash, CancellationToken cancellationToken) =>
        KnowledgeDocumentReadOnlyRepository
            .Summaries(db.KnowledgeDocuments.AsNoTracking().Where(document => document.ContentHash == contentHash))
            .SingleOrDefaultAsync(cancellationToken);

    public void Add(KnowledgeDocument document) => db.KnowledgeDocuments.Add(document);

    public async Task<bool> DeleteAsync(Guid id, CancellationToken cancellationToken) =>
        await db.KnowledgeDocuments.Where(document => document.Id == id).ExecuteDeleteAsync(cancellationToken) > 0;

    private IQueryable<KnowledgeDocument> OfEveryTenant() =>
        db.KnowledgeDocuments.IgnoreQueryFilters([ChatDbContext.TenantFilter]);
}
