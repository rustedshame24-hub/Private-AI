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
            var deleted = exception.Entries.First(entry => entry.Entity is KnowledgeDocument);
            deleted.State = EntityState.Detached;
            throw new KnowledgeDocumentDeletedException(((KnowledgeDocument)deleted.Entity).Id, exception);
        }
        catch (DbUpdateException exception) when (Violates(exception, KnowledgeDocumentConfiguration.ContentHashIndexName))
        {
            throw new DuplicateKnowledgeDocumentException(Refused(exception).ContentHash, exception);
        }
        catch (DbUpdateException exception) when (Violates(exception, KnowledgeDocumentConfiguration.ReplacesIndexName))
        {
            throw new DocumentAlreadyReplacedException(Refused(exception).ReplacesId!.Value, exception);
        }
    }

    private static bool Violates(DbUpdateException exception, string uniqueIndex) =>
        exception.InnerException is PostgresException { SqlState: PostgresErrorCodes.UniqueViolation } violation
        && violation.ConstraintName == uniqueIndex;

    private static KnowledgeDocument Refused(DbUpdateException exception) =>
        exception.Entries.Select(entry => entry.Entity).OfType<KnowledgeDocument>().First();
}
