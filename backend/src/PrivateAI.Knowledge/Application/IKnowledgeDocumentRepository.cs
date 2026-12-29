using PrivateAI.Knowledge.Domain;

namespace PrivateAI.Knowledge.Application;

/// <summary>
/// Loads, adds and deletes documents and their extracted text, for commands; <see cref="IKnowledgeUnitOfWork"/> saves
/// them. Implemented in PrivateAI.Infrastructure (PostgreSQL);
/// use cases only see this interface. Queries read through <see cref="IKnowledgeDocumentReadOnlyRepository"/>.
/// </summary>
public interface IKnowledgeDocumentRepository
{
    /// <summary>Loads a document with its text, or <c>null</c> when it does not exist.</summary>
    Task<KnowledgeDocument?> GetAsync(Guid id, CancellationToken cancellationToken);

    /// <summary>
    /// Every document that is <see cref="DocumentStatus.Ready"/>, oldest upload first. Covers every tenant, as all of them
    /// share one index: only for building it again.
    /// </summary>
    Task<IReadOnlyList<Guid>> ListReadyOfEveryTenantAsync(CancellationToken cancellationToken);

    /// <summary>
    /// A document with its text whichever tenant it belongs to, not tracked; <c>null</c> when it no longer exists. Only for
    /// building the index again.
    /// </summary>
    Task<KnowledgeDocument?> ReadOfAnyTenantAsync(Guid id, CancellationToken cancellationToken);

    /// <summary>
    /// Stores how many chunks a document has after a rebuild or a clean-up, immediately and whichever tenant it belongs to.
    /// </summary>
    Task SetChunkCountAsync(Guid id, int chunkCount, CancellationToken cancellationToken);

    /// <summary>Finds a document without loading its text, or <c>null</c>.</summary>
    Task<KnowledgeDocumentSummary?> FindAsync(Guid id, CancellationToken cancellationToken);

    /// <summary>Finds the document uploaded from a file with this SHA-256, or <c>null</c>.</summary>
    Task<KnowledgeDocumentSummary?> FindByContentHashAsync(string contentHash, CancellationToken cancellationToken);

    /// <summary>
    /// Finds the document in force with this file name, whatever its capitals: the newest that is <see cref="DocumentStatus.Ready"/>,
    /// or else the newest still <see cref="DocumentStatus.Processing"/>. <c>null</c> when there is none.
    /// </summary>
    Task<KnowledgeDocumentSummary?> FindByFileNameAsync(string fileName, CancellationToken cancellationToken);

    /// <summary>Marks a new document to be inserted by the next <see cref="IKnowledgeUnitOfWork.SaveChangesAsync"/>.</summary>
    void Add(KnowledgeDocument document);

    /// <summary>
    /// Marks a document as <see cref="DocumentStatus.Deleting"/> immediately, without waiting for the unit of work and without
    /// loading its text. From then on nothing but <see cref="GetStatusAsync"/> and <see cref="RemoveAsync"/> sees it.
    /// </summary>
    /// <returns>What is left to do for it; <c>null</c> when there was no such document.</returns>
    Task<UnfinishedDocument?> MarkDeletingAsync(Guid id, CancellationToken cancellationToken);

    /// <summary>
    /// Where a document is in its life, <see cref="DocumentStatus.Deleting"/> too; <c>null</c> when it is not or no longer there.
    /// </summary>
    Task<DocumentStatus?> GetStatusAsync(Guid id, CancellationToken cancellationToken);

    /// <summary>
    /// Removes a document marked as <see cref="DocumentStatus.Deleting"/>, and its text, for good. Immediately, without waiting
    /// for the unit of work.
    /// </summary>
    Task RemoveAsync(Guid id, CancellationToken cancellationToken);
}
