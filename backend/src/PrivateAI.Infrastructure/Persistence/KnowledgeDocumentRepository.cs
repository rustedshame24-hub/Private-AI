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
    private const string LikeEscape = "\\";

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

    public Task<KnowledgeDocumentSummary?> FindAsync(Guid id, CancellationToken cancellationToken) =>
        KnowledgeDocumentReadOnlyRepository
            .Summaries(db.KnowledgeDocuments.AsNoTracking().Where(document => document.Id == id))
            .SingleOrDefaultAsync(cancellationToken);

    public Task<KnowledgeDocumentSummary?> FindByContentHashAsync(string contentHash, CancellationToken cancellationToken) =>
        KnowledgeDocumentReadOnlyRepository
            .Summaries(db.KnowledgeDocuments.AsNoTracking().Where(document => document.ContentHash == contentHash))
            .SingleOrDefaultAsync(cancellationToken);

    public Task<KnowledgeDocumentSummary?> FindByFileNameAsync(string fileName, CancellationToken cancellationToken) =>
        KnowledgeDocumentReadOnlyRepository
            .Summaries(db.KnowledgeDocuments
                .AsNoTracking()
                .Where(document => document.Status == DocumentStatus.Ready || document.Status == DocumentStatus.Processing)
                .Where(document => EF.Functions.ILike(document.FileName, LiteralPattern(fileName), LikeEscape))
                .OrderByDescending(document => document.Status == DocumentStatus.Ready)
                .ThenByDescending(document => document.UploadedAt)
                .ThenByDescending(document => document.Id))
            .FirstOrDefaultAsync(cancellationToken);

    public void Add(KnowledgeDocument document) => db.KnowledgeDocuments.Add(document);

    public async Task<UnfinishedDocument?> MarkDeletingAsync(Guid id, CancellationToken cancellationToken)
    {
        var document = db.KnowledgeDocuments.Where(document => document.Id == id);
        var found = await document
            .Select(row => new UnfinishedDocument(row.Id, row.OwnerId, row.TenantId, DocumentStatus.Deleting))
            .SingleOrDefaultAsync(cancellationToken);
        var marked = await document.ExecuteUpdateAsync(
            update => update.SetProperty(row => row.Status, DocumentStatus.Deleting), cancellationToken);
        return marked > 0 ? found : null; // of two requests that delete it at once, one gets it
    }

    public Task<DocumentStatus?> GetStatusAsync(Guid id, CancellationToken cancellationToken) =>
        EvenDeleting(id).Select(document => (DocumentStatus?)document.Status).SingleOrDefaultAsync(cancellationToken);

    public Task RemoveAsync(Guid id, CancellationToken cancellationToken) =>
        EvenDeleting(id).Where(document => document.Status == DocumentStatus.Deleting).ExecuteDeleteAsync(cancellationToken);

    private IQueryable<KnowledgeDocument> EvenDeleting(Guid id) =>
        db.KnowledgeDocuments.IgnoreQueryFilters([ChatDbContext.DeletingFilter]).Where(document => document.Id == id);

    private IQueryable<KnowledgeDocument> OfEveryTenant() =>
        db.KnowledgeDocuments.IgnoreQueryFilters([ChatDbContext.TenantFilter]);

    /// <summary>A file name may contain the signs that mean "anything" in a pattern: "stok_100%.pdf".</summary>
    private static string LiteralPattern(string text) => text
        .Replace(LikeEscape, LikeEscape + LikeEscape, StringComparison.Ordinal)
        .Replace("%", LikeEscape + "%", StringComparison.Ordinal)
        .Replace("_", LikeEscape + "_", StringComparison.Ordinal);
}
