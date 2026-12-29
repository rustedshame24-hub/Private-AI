using Microsoft.EntityFrameworkCore;
using Npgsql;
using PrivateAI.Infrastructure.Persistence.Configurations;
using PrivateAI.Knowledge.Application;
using PrivateAI.Knowledge.Domain;

namespace PrivateAI.Infrastructure.Persistence;

/// <summary><see cref="IKnowledgeUnitOfWork"/> on the request's <see cref="ChatDbContext"/>, which the repositories share.</summary>
internal sealed class KnowledgeUnitOfWork(ChatDbContext db) : IKnowledgeUnitOfWork
{
    public async Task SaveChangesAsync(CancellationToken cancellationToken)
    {
        try
        {
            await db.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateConcurrencyException exception)
        {
            // An UPDATE matched no row with the status it was loaded with: another request deleted the document meanwhile.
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
