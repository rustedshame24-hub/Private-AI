using Microsoft.EntityFrameworkCore;
using Npgsql;
using PrivateAI.Infrastructure.Persistence.Configurations;
using PrivateAI.Knowledge.Application;
using PrivateAI.Knowledge.Domain;

namespace PrivateAI.Infrastructure.Persistence;

/// <summary>
/// <see cref="IKnowledgeDocumentRepository"/> on PostgreSQL via EF Core. Loaded documents are tracked, so their
/// changes are written by the next save.
/// </summary>
internal sealed class KnowledgeDocumentRepository(ChatDbContext db) : IKnowledgeDocumentRepository
{
    public Task<KnowledgeDocument?> GetAsync(Guid id, CancellationToken cancellationToken) =>
        db.KnowledgeDocuments.SingleOrDefaultAsync(document => document.Id == id, cancellationToken);

    public Task<KnowledgeDocumentSummary?> FindByContentHashAsync(string contentHash, CancellationToken cancellationToken) =>
        KnowledgeDocumentReadOnlyRepository
            .Summaries(db.KnowledgeDocuments.AsNoTracking().Where(document => document.ContentHash == contentHash))
            .SingleOrDefaultAsync(cancellationToken);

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
}
