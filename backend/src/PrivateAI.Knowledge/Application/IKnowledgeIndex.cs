using PrivateAI.Knowledge.Contracts;
using PrivateAI.SharedKernel.Identity;

namespace PrivateAI.Knowledge.Application;

/// <summary>
/// Vector index of document chunks. Implemented in PrivateAI.RAG (Qdrant). Holds each chunk's text
/// next to its vector, so a search answers with quotable text in one round trip.
/// </summary>
public interface IKnowledgeIndex
{
    /// <summary>What the index in use was built with; <c>null</c> when there is none, or only one from before recipes were stored.</summary>
    /// <exception cref="KnowledgeIndexException">The index server is unreachable or rejected the request.</exception>
    Task<IndexRecipe?> FindRecipeAsync(CancellationToken cancellationToken);

    /// <summary>
    /// Starts a new, empty index next to the one in use, which keeps answering until the new one is finished. What an
    /// earlier build left unfinished is removed.
    /// </summary>
    /// <exception cref="KnowledgeIndexException">The index server is unreachable or rejected the request.</exception>
    Task<IKnowledgeIndexBuild> BeginBuildAsync(IndexRecipe recipe, CancellationToken cancellationToken);

    /// <summary>Adds chunks, or replaces chunks with the same document and index.</summary>
    /// <exception cref="KnowledgeIndexException">The index is unreachable or rejected the request.</exception>
    Task UpsertAsync(IReadOnlyList<KnowledgeChunk> chunks, CancellationToken cancellationToken);

    /// <summary>Removes every chunk of a document. Does nothing when there are none, or no index.</summary>
    /// <exception cref="KnowledgeIndexException">The index is unreachable or rejected the request.</exception>
    Task DeleteDocumentAsync(Guid documentId, CancellationToken cancellationToken);

    /// <summary>Finds the chunks closest in meaning to the question, best first.</summary>
    /// <param name="tenant">The organisation whose documents are searched; the index holds those of every one.</param>
    /// <param name="queryVector">The embedded question.</param>
    /// <param name="limit">Maximum number of chunks to return.</param>
    /// <param name="minScore">Similarity (0 to 1) a chunk needs to count as relevant.</param>
    /// <param name="cancellationToken">Cancels the search.</param>
    /// <exception cref="KnowledgeIndexException">The index is unreachable or rejected the request.</exception>
    Task<IReadOnlyList<KnowledgeIndexHit>> SearchAsync(
        TenantId tenant, ReadOnlyMemory<float> queryVector, int limit, double minScore, CancellationToken cancellationToken);

    /// <summary>
    /// Finds the chunks that mention one of these codes, the closest in meaning to the question first. However little they are
    /// alike, as a report with the right number may be written in other words.
    /// </summary>
    /// <param name="tenant">The organisation whose documents are searched.</param>
    /// <param name="queryVector">The embedded question.</param>
    /// <param name="codes">Keys as in <see cref="KnowledgeChunk.Codes"/>; at least one.</param>
    /// <param name="limit">Maximum number of chunks to return.</param>
    /// <param name="cancellationToken">Cancels the search.</param>
    /// <exception cref="KnowledgeIndexException">The index is unreachable or rejected the request.</exception>
    Task<IReadOnlyList<KnowledgeIndexHit>> SearchCodesAsync(
        TenantId tenant, ReadOnlyMemory<float> queryVector, IReadOnlyCollection<string> codes, int limit, CancellationToken cancellationToken);

    /// <summary>
    /// Finds the chunks that share rare words with the question (BM25), the closest in meaning first. A name such as
    /// "Ratna" says little to the embedding model, and is in one document only.
    /// </summary>
    /// <param name="tenant">The organisation whose documents are searched.</param>
    /// <param name="queryVector">The embedded question.</param>
    /// <param name="text">The question.</param>
    /// <param name="limit">Maximum number of chunks to return.</param>
    /// <param name="minScore">Similarity in meaning a chunk still needs, as a rare word may have been about something else.</param>
    /// <param name="cancellationToken">Cancels the search.</param>
    /// <exception cref="KnowledgeIndexException">The index is unreachable or rejected the request.</exception>
    Task<IReadOnlyList<KnowledgeIndexHit>> SearchWordsAsync(
        TenantId tenant, ReadOnlyMemory<float> queryVector, string text, int limit, double minScore, CancellationToken cancellationToken);

    /// <summary>Reads chunks by their place, to give the text around a chunk that was found. Places without a chunk are left out.</summary>
    /// <exception cref="KnowledgeIndexException">The index is unreachable or rejected the request.</exception>
    Task<IReadOnlyDictionary<ChunkPlace, TextChunk>> ReadAsync(
        IReadOnlyCollection<ChunkPlace> places, CancellationToken cancellationToken);
}

/// <summary>An index being built, which nobody searches until it is finished.</summary>
public interface IKnowledgeIndexBuild
{
    /// <summary>Adds chunks, or replaces chunks with the same document and index.</summary>
    /// <exception cref="KnowledgeIndexException">The index server is unreachable or rejected the request.</exception>
    Task UpsertAsync(IReadOnlyList<KnowledgeChunk> chunks, CancellationToken cancellationToken);

    /// <summary>Puts this index in use, in one step, and removes the one it replaces.</summary>
    /// <exception cref="KnowledgeIndexException">The index server is unreachable or rejected the request.</exception>
    Task FinishAsync(CancellationToken cancellationToken);
}

/// <summary>A chunk with its vector, ready to be stored in the index. Changing it takes a new <see cref="IndexRecipe.CurrentSchema"/>.</summary>
/// <param name="Codes">Keys of the codes it mentions, itself or in its headings or the name of its file (<see cref="DocumentCodes"/>).</param>
public sealed record KnowledgeChunk(
    TenantId TenantId, UserId OwnerId, Guid DocumentId, TextChunk Content, ReadOnlyMemory<float> Vector, IReadOnlyList<string> Codes);

/// <summary>Where a chunk is: its document, and its position in it.</summary>
public readonly record struct ChunkPlace(Guid DocumentId, int Index);

/// <summary>A chunk found by a search, with how similar it is to the question (higher is closer).</summary>
public sealed record KnowledgeIndexHit(Guid DocumentId, TextChunk Content, double Score);
