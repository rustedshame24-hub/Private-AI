using Microsoft.EntityFrameworkCore;
using Npgsql;
using PrivateAI.Application.Knowledge;
using PrivateAI.Domain.Knowledge;
using PrivateAI.Infrastructure.Persistence.Configurations;

namespace PrivateAI.Infrastructure.Persistence;

/// <summary>
/// <see cref="IKnowledgeDocumentRepository"/> on PostgreSQL via EF Core. Summaries are projected in
/// SQL, so lists never load the (possibly megabytes of) extracted text.
/// </summary>
internal sealed class KnowledgeDocumentRepository(ChatDbContext db) : IKnowledgeDocumentRepository
{
    public Task<KnowledgeDocument?> GetAsync(Guid id, CancellationToken cancellationToken) =>
        db.KnowledgeDocuments.SingleOrDefaultAsync(document => document.Id == id, cancellationToken);

    public async Task<IReadOnlyList<KnowledgeDocumentSummary>> ListAsync(int limit, CancellationToken cancellationToken)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(limit);

        return await Summaries(db.KnowledgeDocuments.AsNoTracking()
                .OrderByDescending(document => document.UploadedAt)
                .ThenByDescending(document => document.Id)
                .Take(limit))
            .ToListAsync(cancellationToken);
    }

    public async Task<IReadOnlyList<Guid>> ListProcessingIdsAsync(CancellationToken cancellationToken) =>
        await db.KnowledgeDocuments
            .AsNoTracking()
            .Where(document => document.Status == DocumentStatus.Processing)
            .OrderBy(document => document.UploadedAt)
            .ThenBy(document => document.Id)
            .Select(document => document.Id)
            .ToListAsync(cancellationToken);

    public Task<KnowledgeDocumentSummary?> FindByContentHashAsync(string contentHash, CancellationToken cancellationToken) =>
        Summaries(db.KnowledgeDocuments.AsNoTracking().Where(document => document.ContentHash == contentHash))
            .SingleOrDefaultAsync(cancellationToken);

    public async Task<IReadOnlyDictionary<Guid, string>> GetReadyFileNamesAsync(
        IReadOnlyCollection<Guid> ids, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(ids);

        var idList = ids.ToArray();
        return await db.KnowledgeDocuments
            .AsNoTracking()
            .Where(document => idList.Contains(document.Id) && document.Status == DocumentStatus.Ready)
            .ToDictionaryAsync(document => document.Id, document => document.FileName, cancellationToken);
    }

    public Task<bool> AnyReadyAsync(CancellationToken cancellationToken) =>
        db.KnowledgeDocuments.AnyAsync(document => document.Status == DocumentStatus.Ready, cancellationToken);

    public void Add(KnowledgeDocument document) => db.KnowledgeDocuments.Add(document);

    public async Task<bool> DeleteAsync(Guid id, CancellationToken cancellationToken) =>
        await db.KnowledgeDocuments.Where(document => document.Id == id).ExecuteDeleteAsync(cancellationToken) > 0;

    public async Task SaveChangesAsync(CancellationToken cancellationToken)
    {
        try
        {
            await db.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateConcurrencyException exception)
        {
            // An UPDATE matched no row: another request deleted the document after it was loaded.
            var documentId = exception.Entries.Select(entry => entry.Entity).OfType<KnowledgeDocument>().First().Id;
            throw new KnowledgeDocumentDeletedException(documentId, exception);
        }
        catch (DbUpdateException exception) when (exception.InnerException is PostgresException
        {
            SqlState: PostgresErrorCodes.UniqueViolation,
            ConstraintName: KnowledgeDocumentConfiguration.ContentHashIndexName,
        })
        {
            var contentHash = exception.Entries.Select(entry => entry.Entity).OfType<KnowledgeDocument>().First().ContentHash;
            throw new DuplicateKnowledgeDocumentException(contentHash, exception);
        }
    }

    private static IQueryable<KnowledgeDocumentSummary> Summaries(IQueryable<KnowledgeDocument> documents) =>
        documents.Select(document => new KnowledgeDocumentSummary(
            document.Id,
            document.FileName,
            document.Kind,
            document.SizeBytes,
            document.Status,
            document.FailureReason,
            document.ChunkCount,
            document.UploadedAt,
            document.ProcessedAt));
}
