using PrivateAI.Knowledge.Contracts;
using PrivateAI.SharedKernel.Identity;
using PrivateAI.SharedKernel.Search;

namespace PrivateAI.Knowledge.Application;

/// <param name="Passages">
/// First those that mention a code of the question, then the most similar, then those that share rare words with it. Empty when
/// none is similar enough, or when no document mentions a code that is clearly asked for.
/// </param>
/// <param name="MissingCodes">Those codes, as the question writes them; empty when that is not why nothing was found.</param>
public sealed record PassageSearchResult(IReadOnlyList<KnowledgeSearchResult> Passages, IReadOnlyList<string> MissingCodes);

/// <summary>
/// Finds the passages that answer a question: embed the question, ask the index for the chunks that mention its codes, for
/// the closest ones and for those that share rare words, keep only chunks of documents that are ready, and add the text around
/// them. Shared by the search the user types and the chat, so both find the same.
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

    /// <param name="question">The question, trimmed and within the length limit; after the one it goes on from, if any.</param>
    /// <param name="limit">Most passages to return.</param>
    /// <param name="cancellationToken">Cancels the search.</param>
    /// <exception cref="EmbeddingModelException">The embedding model is unavailable.</exception>
    /// <exception cref="SearchIndexException">The index is unavailable, or the first one is not finished.</exception>
    public async Task<PassageSearchResult> FindAsync(string question, int limit, CancellationToken cancellationToken)
    {
        var recipe = await index.FindRecipeAsync(cancellationToken) ?? throw new SearchIndexException(SearchIndexError.Preparing, "The document index is being prepared. Try again in a moment.");
        var vector = await embedder.EmbedQueryAsync(question, recipe.Embedding, cancellationToken);
        var asked = recipe.HasCodes ? DocumentCodes.AskedIn(question) : null;
        IReadOnlyList<KnowledgeIndexHit> withCode = asked is null
            ? []
            : await index.SearchCodesAsync(user.TenantId, vector, asked.Keys, limit * ChunksPerPassage, cancellationToken);
        var closest = await index.SearchAsync(user.TenantId, vector, limit * ChunksPerPassage, options.MinRelevanceScore, cancellationToken);
        if (options.WordSearch && recipe.HasWords)
        {
            // Behind the closest: one that is among those as well makes no second passage.
            closest = [.. closest, .. await index.SearchWordsAsync(
                user.TenantId, vector, question, limit * ChunksPerPassage, options.MinWordMatchScore, cancellationToken)];
        }

        // The index can hold chunks of documents still processing, failed, replaced or just deleted;
        // only documents the database says are ready may be cited.
        var ready = await documents.GetReadyAsync(
            [.. withCode.Concat(closest).Select(hit => hit.DocumentId).Distinct()], cancellationToken);
        withCode = [.. withCode.Where(hit => ready.ContainsKey(hit.DocumentId))];
        if (asked is { MustExist: true } && withCode.Count == 0)
        {
            return new PassageSearchResult([], asked.Written);
        }

        closest = [.. closest.Where(hit => ready.ContainsKey(hit.DocumentId))];
        var neighbours = await index.ReadAsync(PassageBuilder.PlacesAround(withCode.Concat(closest)), cancellationToken);
        var passages = new PassageBuilder(neighbours, options.MaxPassageCharacters);

        return new PassageSearchResult(
        [
            .. Passages(withCode, PlacesForCodes(limit, withCode, closest))
                .Concat(Passages(closest, limit))
                .Take(limit)
                .Select(passage => new KnowledgeSearchResult(
                    passage.Hit.DocumentId,
                    ready[passage.Hit.DocumentId].FileName,
                    passage.Hit.Content.PageNumber,
                    passage.Hit.Content.Index,
                    passage.Text!,
                    passage.Hit.Score,
                    PassageBuilder.BelowHeading(passage.Hit.Content.Heading, passage.Hit.Content.Text),
                    ready[passage.Hit.DocumentId].Version,
                    ready[passage.Hit.DocumentId].UploadedAt)),
        ], MissingCodes: []);

        // Lazy on purpose: a chunk belongs to the first passage that takes it, so those with a code come first.
        IEnumerable<(KnowledgeIndexHit Hit, string? Text)> Passages(IEnumerable<KnowledgeIndexHit> hits, int most) => hits
            .Select(hit => (Hit: hit, Text: passages.TextAround(hit)))
            .Where(passage => passage.Text is not null)
            .Take(most);
    }

    /// <summary>
    /// How many passages may be there for their code. "Cara ganti mold di M-05" is answered by the instructions for any machine,
    /// so when those are closer than everything about M-05, one place is theirs.
    /// </summary>
    private static int PlacesForCodes(int limit, IReadOnlyList<KnowledgeIndexHit> withCode, IReadOnlyList<KnowledgeIndexHit> closest) =>
        limit > 1 && withCode.Count > 0 && closest.Count > 0 && closest[0].Score > withCode[0].Score ? limit - 1 : limit;
}
