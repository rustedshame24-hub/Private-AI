using PrivateAI.Knowledge.Domain;

namespace PrivateAI.Knowledge.Application;

/// <summary>
/// Reads documents for queries, straight into the shape that is needed and never with their text. Implemented in
/// PrivateAI.Infrastructure (PostgreSQL). Commands load and change documents through
/// <see cref="IKnowledgeDocumentRepository"/>.
/// </summary>
public interface IKnowledgeDocumentReadOnlyRepository
{
    /// <summary>Lists documents without their text, newest upload first.</summary>
    /// <param name="limit">Maximum number of documents to return.</param>
    /// <param name="cancellationToken">Cancels the read.</param>
    Task<IReadOnlyList<KnowledgeDocumentSummary>> ListAsync(int limit, CancellationToken cancellationToken);

    /// <summary>
    /// Documents still <see cref="DocumentStatus.Processing"/> or <see cref="DocumentStatus.Deleting"/>, and those
    /// <see cref="DocumentStatus.Replaced"/> that still have chunks in the index, oldest upload first.
    /// The one read that covers every tenant: the background worker resumes them all after a restart, each on behalf of who
    /// uploaded it.
    /// </summary>
    Task<IReadOnlyList<UnfinishedDocument>> ListUnfinishedAsync(CancellationToken cancellationToken);

    /// <summary>
    /// File names of the given documents that are <see cref="DocumentStatus.Ready"/>. Documents that are
    /// still processing, failed, replaced or deleted are left out, so search never cites them.
    /// </summary>
    Task<IReadOnlyDictionary<Guid, string>> GetReadyFileNamesAsync(
        IReadOnlyCollection<Guid> ids, CancellationToken cancellationToken);

    /// <summary>Whether any document is <see cref="DocumentStatus.Ready"/>, so the documents can answer a question.</summary>
    Task<bool> AnyReadyAsync(CancellationToken cancellationToken);
}
