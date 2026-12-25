using PrivateAI.Knowledge.Domain;

namespace PrivateAI.Knowledge.Application;

/// <summary>
/// Stores documents and their extracted text, for commands. Implemented in PrivateAI.Infrastructure (PostgreSQL);
/// use cases only see this interface. Queries read through <see cref="IKnowledgeDocumentReadOnlyRepository"/>.
/// </summary>
public interface IKnowledgeDocumentRepository
{
    /// <summary>Loads a document with its text, or <c>null</c> when it does not exist.</summary>
    Task<KnowledgeDocument?> GetAsync(Guid id, CancellationToken cancellationToken);

    /// <summary>Finds the document uploaded from a file with this SHA-256, or <c>null</c>.</summary>
    Task<KnowledgeDocumentSummary?> FindByContentHashAsync(string contentHash, CancellationToken cancellationToken);

    /// <summary>Marks a new document to be inserted by the next <see cref="SaveChangesAsync"/>.</summary>
    void Add(KnowledgeDocument document);

    /// <summary>Deletes a document and its text immediately.</summary>
    /// <returns><c>false</c> when there was no such document.</returns>
    Task<bool> DeleteAsync(Guid id, CancellationToken cancellationToken);

    /// <summary>Writes added documents and status changes of loaded documents, all or nothing.</summary>
    /// <exception cref="DuplicateKnowledgeDocumentException">A document with the same content hash was saved first.</exception>
    /// <exception cref="KnowledgeDocumentDeletedException">A loaded document was deleted by another request meanwhile.</exception>
    Task SaveChangesAsync(CancellationToken cancellationToken);
}
