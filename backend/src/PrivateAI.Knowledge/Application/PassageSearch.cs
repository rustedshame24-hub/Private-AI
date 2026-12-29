using PrivateAI.Knowledge.Contracts;

namespace PrivateAI.Knowledge.Application;

/// <summary>
/// Finds the passages that answer a question: embed the question, ask the index for the closest chunks, and keep only
/// chunks of documents that are ready. Shared by the search the user types and the chat, so both find the same.
/// </summary>
public sealed class PassageSearch(
    IKnowledgeDocumentReadOnlyRepository documents,
    ITextEmbedder embedder,
    IKnowledgeIndex index,
    KnowledgeOptions options)
{
    /// <param name="question">The question, trimmed and within the length limit.</param>
    /// <param name="limit">Most passages to return.</param>
    /// <param name="cancellationToken">Cancels the search.</param>
    /// <returns>The passages, most similar first; empty when none is similar enough.</returns>
    /// <exception cref="EmbeddingModelException">The embedding model is unavailable.</exception>
    /// <exception cref="KnowledgeIndexException">The index is unavailable, or the first one is not finished.</exception>
    public async Task<IReadOnlyList<KnowledgeSearchResult>> FindAsync(string question, int limit, CancellationToken cancellationToken)
    {
        var recipe = await index.FindRecipeAsync(cancellationToken) ?? throw KnowledgeIndexException.Preparing();
        var vector = await embedder.EmbedQueryAsync(question, recipe.Embedding, cancellationToken);
        var hits = await index.SearchAsync(vector, limit, options.MinRelevanceScore, cancellationToken);
        if (hits.Count == 0)
        {
            return [];
        }

        // The index can hold chunks of documents still processing, failed, or just deleted;
        // only documents the database says are ready may be cited.
        var fileNames = await documents.GetReadyFileNamesAsync(
            [.. hits.Select(hit => hit.DocumentId).Distinct()], cancellationToken);

        return
        [
            .. hits
                .Where(hit => fileNames.ContainsKey(hit.DocumentId))
                .Select(hit => new KnowledgeSearchResult(
                    hit.DocumentId, fileNames[hit.DocumentId], hit.PageNumber, hit.ChunkIndex, hit.Text, hit.Score)),
        ];
    }
}
