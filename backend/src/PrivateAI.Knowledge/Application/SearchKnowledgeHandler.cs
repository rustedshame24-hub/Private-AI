namespace PrivateAI.Knowledge.Application;

/// <summary>
/// Use case "find the passages that answer a question": embed the question, ask the index for the
/// closest chunks, and keep only chunks of documents that are ready.
/// </summary>
public sealed class SearchKnowledgeHandler(
    IKnowledgeDocumentRepository repository,
    ITextEmbedder embedder,
    IKnowledgeIndex index,
    KnowledgeOptions options)
{
    /// <exception cref="EmbeddingModelException">The embedding model is unavailable.</exception>
    /// <exception cref="KnowledgeIndexException">The index is unavailable.</exception>
    public async Task<SearchKnowledgeOutcome> SearchAsync(SearchKnowledgeQuery query, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(query);

        if (Validate(query, out var question, out var limit) is { } invalid)
        {
            return invalid;
        }

        var vector = await embedder.EmbedQueryAsync(question, cancellationToken);
        var hits = await index.SearchAsync(vector, limit, options.MinRelevanceScore, cancellationToken);
        if (hits.Count == 0)
        {
            return new KnowledgeSearchCompleted([]);
        }

        // The index can hold chunks of documents still processing, failed, or just deleted;
        // only documents the database says are ready may be cited.
        var fileNames = await repository.GetReadyFileNamesAsync(
            [.. hits.Select(hit => hit.DocumentId).Distinct()], cancellationToken);

        return new KnowledgeSearchCompleted(
        [
            .. hits
                .Where(hit => fileNames.ContainsKey(hit.DocumentId))
                .Select(hit => new KnowledgeSearchResult(
                    hit.DocumentId, fileNames[hit.DocumentId], hit.PageNumber, hit.ChunkIndex, hit.Text, hit.Score)),
        ]);
    }

    private InvalidSearchInput? Validate(SearchKnowledgeQuery query, out string question, out int limit)
    {
        question = query.Query?.Trim() ?? string.Empty;
        limit = query.Limit ?? options.DefaultSearchResults;

        if (question.Length == 0)
        {
            return new InvalidSearchInput("query", "Query must not be empty.");
        }

        if (question.Length > options.MaxQueryLength)
        {
            return new InvalidSearchInput("query", $"Query must be at most {options.MaxQueryLength} characters.");
        }

        return limit < 1 || limit > options.MaxSearchResults
            ? new InvalidSearchInput("limit", $"limit must be between 1 and {options.MaxSearchResults}.")
            : null;
    }
}
