using PrivateAI.Knowledge.Contracts;
using PrivateAI.SharedKernel.Identity;

namespace PrivateAI.Knowledge.Application;

/// <summary>
/// Finds the passages that answer a question: embed the question, ask the index for the closest chunks, keep only chunks
/// of documents that are ready, and add the text around them. Shared by the search the user types and the chat, so both
/// find the same.
/// </summary>
public sealed class PassageSearch(
    IKnowledgeDocumentReadOnlyRepository documents,
    ITextEmbedder embedder,
    IKnowledgeIndex index,
    ICurrentUser user,
    KnowledgeOptions options)
{
    /// <summary>Chunks looked for per passage wanted: several often come from one section, and then make one passage.</summary>
    private const int ChunksPerPassage = 3;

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
        var hits = await index.SearchAsync(user.TenantId, vector, limit * ChunksPerPassage, options.MinRelevanceScore, cancellationToken);
        if (hits.Count == 0)
        {
            return [];
        }

        // The index can hold chunks of documents still processing, failed, or just deleted;
        // only documents the database says are ready may be cited.
        var fileNames = await documents.GetReadyFileNamesAsync(
            [.. hits.Select(hit => hit.DocumentId).Distinct()], cancellationToken);
        var ready = hits.Where(hit => fileNames.ContainsKey(hit.DocumentId)).ToList();
        var neighbours = await index.ReadAsync(PassageBuilder.PlacesAround(ready), cancellationToken);
        var passages = new PassageBuilder(neighbours, options.MaxPassageCharacters);

        return
        [
            .. ready
                .Select(hit => (Hit: hit, Text: passages.TextAround(hit)))
                .Where(passage => passage.Text is not null)
                .Take(limit)
                .Select(passage => new KnowledgeSearchResult(
                    passage.Hit.DocumentId,
                    fileNames[passage.Hit.DocumentId],
                    passage.Hit.Content.PageNumber,
                    passage.Hit.Content.Index,
                    passage.Text!,
                    passage.Hit.Score,
                    PassageBuilder.BelowHeading(passage.Hit.Content.Heading, passage.Hit.Content.Text))),
        ];
    }
}
