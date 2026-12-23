using PrivateAI.Domain.Knowledge;

namespace PrivateAI.Application.Knowledge;

/// <summary>
/// Stores documents and their extracted text. Implemented in PrivateAI.Infrastructure (PostgreSQL);
/// use cases only see this interface.
/// </summary>
public interface IKnowledgeDocumentRepository
{
    /// <summary>Loads a document with its text, or <c>null</c> when it does not exist.</summary>
    Task<KnowledgeDocument?> GetAsync(Guid id, CancellationToken cancellationToken);

    /// <summary>Lists documents without their text, newest upload first.</summary>
    /// <param name="limit">Maximum number of documents to return.</param>
    Task<IReadOnlyList<KnowledgeDocumentSummary>> ListAsync(int limit, CancellationToken cancellationToken);

    /// <summary>
    /// Ids of documents still <see cref="DocumentStatus.Processing"/>, oldest upload first. The background
    /// worker queues them again after a restart, so an interrupted document is not stuck forever.
    /// </summary>
    Task<IReadOnlyList<Guid>> ListProcessingIdsAsync(CancellationToken cancellationToken);

    /// <summary>Finds the document uploaded from a file with this SHA-256, or <c>null</c>.</summary>
    Task<KnowledgeDocumentSummary?> FindByContentHashAsync(string contentHash, CancellationToken cancellationToken);

    /// <summary>
    /// File names of the given documents that are <see cref="DocumentStatus.Ready"/>. Documents that are
    /// still processing, failed or deleted are left out, so search never cites them.
    /// </summary>
    Task<IReadOnlyDictionary<Guid, string>> GetReadyFileNamesAsync(
        IReadOnlyCollection<Guid> ids, CancellationToken cancellationToken);

    /// <summary>
    /// Whether any document is <see cref="DocumentStatus.Ready"/>, so the documents can answer a question. When none
    /// is, the answer source picker does not offer them.
    /// </summary>
    Task<bool> AnyReadyAsync(CancellationToken cancellationToken);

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
