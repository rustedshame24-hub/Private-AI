using PrivateAI.Knowledge.Domain;

namespace PrivateAI.Knowledge.Application;

/// <summary>What a citation says about its document.</summary>
/// <param name="Version">1, or one more than the document it replaced.</param>
/// <param name="UploadedAt">When this version was uploaded.</param>
public sealed record CitedDocument(string FileName, int Version, DateTimeOffset UploadedAt);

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
    /// What to cite of the given documents that are <see cref="DocumentStatus.Ready"/>. Documents that are
    /// still processing, failed, replaced or deleted are left out, so search never cites them.
    /// </summary>
    Task<IReadOnlyDictionary<Guid, CitedDocument>> GetReadyAsync(
        IReadOnlyCollection<Guid> ids, CancellationToken cancellationToken);

    /// <summary>Whether any document is <see cref="DocumentStatus.Ready"/>, so the documents can answer a question.</summary>
    Task<bool> AnyReadyAsync(CancellationToken cancellationToken);
}
