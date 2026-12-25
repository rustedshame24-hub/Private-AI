namespace PrivateAI.Knowledge.Application;

/// <summary>
/// Saves what a command changed through <see cref="IKnowledgeDocumentRepository"/>, as one transaction. Only command
/// handlers take it, so each use case shows where its data is written. Implemented in PrivateAI.Infrastructure
/// (PostgreSQL); the vector index is not part of it.
/// </summary>
public interface IKnowledgeUnitOfWork
{
    /// <summary>Writes added documents and status changes of loaded documents, all or nothing.</summary>
    /// <exception cref="DuplicateKnowledgeDocumentException">A document with the same content hash was saved first.</exception>
    /// <exception cref="KnowledgeDocumentDeletedException">A loaded document was deleted by another request meanwhile.</exception>
    Task SaveChangesAsync(CancellationToken cancellationToken);
}
