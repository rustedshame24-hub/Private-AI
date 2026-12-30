using Microsoft.EntityFrameworkCore;
using PrivateAI.Knowledge.Application;
using PrivateAI.Knowledge.Domain;

namespace PrivateAI.Infrastructure.Persistence;

/// <summary>
/// <see cref="IKnowledgeDocumentReadOnlyRepository"/> on PostgreSQL via EF Core. Nothing is tracked, and summaries are
/// projected in SQL, so lists never load the (possibly megabytes of) extracted text.
/// </summary>
internal sealed class KnowledgeDocumentReadOnlyRepository(ChatDbContext db) : IKnowledgeDocumentReadOnlyRepository
{
    public async Task<IReadOnlyList<KnowledgeDocumentSummary>> ListAsync(int limit, CancellationToken cancellationToken)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(limit);

        return await Summaries(db.KnowledgeDocuments.AsNoTracking()
                .OrderByDescending(document => document.UploadedAt)
                .ThenByDescending(document => document.Id)
                .Take(limit))
            .ToListAsync(cancellationToken);
    }

    public async Task<IReadOnlyList<UnfinishedDocument>> ListUnfinishedAsync(CancellationToken cancellationToken) =>
        await db.KnowledgeDocuments
            .IgnoreQueryFilters([ChatDbContext.TenantFilter, ChatDbContext.DeletingFilter])
            .AsNoTracking()
            .Where(document => document.Status == DocumentStatus.Processing
                || document.Status == DocumentStatus.Deleting
                || (document.Status == DocumentStatus.Replaced && document.ChunkCount > 0))
            .OrderBy(document => document.UploadedAt)
            .ThenBy(document => document.Id)
            .Select(document => new UnfinishedDocument(document.Id, document.OwnerId, document.TenantId, document.Status))
            .ToListAsync(cancellationToken);

    public async Task<IReadOnlyDictionary<Guid, CitedDocument>> GetReadyAsync(
        IReadOnlyCollection<Guid> ids, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(ids);

        var idList = ids.ToArray();
        return await db.KnowledgeDocuments
            .AsNoTracking()
            .Where(document => idList.Contains(document.Id) && document.Status == DocumentStatus.Ready)
            .Select(document => new { document.Id, Cited = new CitedDocument(document.FileName, document.Version, document.UploadedAt) })
            .ToDictionaryAsync(document => document.Id, document => document.Cited, cancellationToken);
    }

    public Task<bool> AnyReadyAsync(CancellationToken cancellationToken) =>
        db.KnowledgeDocuments.AnyAsync(document => document.Status == DocumentStatus.Ready, cancellationToken);

    /// <summary>Everything about the documents except their text, selected in SQL.</summary>
    internal static IQueryable<KnowledgeDocumentSummary> Summaries(IQueryable<KnowledgeDocument> documents) =>
        documents.Select(document => new KnowledgeDocumentSummary(
            document.Id,
            document.FileName,
            document.Kind,
            document.SizeBytes,
            document.Status,
            document.FailureReason,
            document.ChunkCount,
            document.UploadedAt,
            document.ProcessedAt,
            document.Version,
            document.ReplacesId));
}
