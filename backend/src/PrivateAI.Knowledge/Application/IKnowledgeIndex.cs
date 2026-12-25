namespace PrivateAI.Knowledge.Application;

/// <summary>
/// Vector index of document chunks. Implemented in PrivateAI.RAG (Qdrant). Holds each chunk's text
/// next to its vector, so a search answers with quotable text in one round trip.
/// </summary>
public interface IKnowledgeIndex
{
    /// <summary>Adds chunks, or replaces chunks with the same document and index.</summary>
    /// <exception cref="KnowledgeIndexException">The index is unreachable or rejected the request.</exception>
    Task UpsertAsync(IReadOnlyList<KnowledgeChunk> chunks, CancellationToken cancellationToken);

    /// <summary>Removes every chunk of a document. Does nothing when there are none.</summary>
    /// <exception cref="KnowledgeIndexException">The index is unreachable or rejected the request.</exception>
    Task DeleteDocumentAsync(Guid documentId, CancellationToken cancellationToken);

    /// <summary>Finds the chunks closest in meaning to the question, best first.</summary>
    /// <param name="queryVector">The embedded question.</param>
    /// <param name="limit">Maximum number of chunks to return.</param>
    /// <param name="minScore">Similarity (0 to 1) a chunk needs to count as relevant.</param>
    /// <param name="cancellationToken">Cancels the search.</param>
    /// <exception cref="KnowledgeIndexException">The index is unreachable or rejected the request.</exception>
    Task<IReadOnlyList<KnowledgeIndexHit>> SearchAsync(
        ReadOnlyMemory<float> queryVector, int limit, double minScore, CancellationToken cancellationToken);
}

/// <summary>A chunk with its vector, ready to be stored in the index.</summary>
public sealed record KnowledgeChunk(Guid DocumentId, int Index, int? PageNumber, string Text, ReadOnlyMemory<float> Vector);

/// <summary>A chunk found by a search, with how similar it is to the question (higher is closer).</summary>
public sealed record KnowledgeIndexHit(Guid DocumentId, int ChunkIndex, int? PageNumber, string Text, double Score);

/// <summary>An expected failure of the vector index, as opposed to a bug in this application.</summary>
public sealed class KnowledgeIndexException : Exception
{
    public KnowledgeIndexException(string message, Exception? innerException = null)
        : base(message, innerException)
    {
    }
}
