using Mediator;
using PrivateAI.Knowledge.Contracts;
using PrivateAI.SharedKernel.Messaging;
using PrivateAI.SharedKernel.Search;

namespace PrivateAI.Knowledge.Application.SearchKnowledge;

/// <summary>Use case "the user searches the documents". The input is already checked by <see cref="SearchKnowledgeValidator"/>.</summary>
public sealed class SearchKnowledgeHandler(PassageSearch search, KnowledgeOptions options)
    : IQueryHandler<SearchKnowledgeQuery, Validated<IReadOnlyList<KnowledgeSearchResult>>>
{
    /// <exception cref="EmbeddingModelException">The embedding model is unavailable.</exception>
    /// <exception cref="SearchIndexException">The index is unavailable.</exception>
    public async ValueTask<Validated<IReadOnlyList<KnowledgeSearchResult>>> Handle(
        SearchKnowledgeQuery query, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(query);

        var found = await search.FindAsync(query.Query!.Trim(), query.Limit ?? options.DefaultSearchResults, cancellationToken);
        return Validated.Accept(found.Passages);
    }
}
