using Mediator;
using PrivateAI.Knowledge.Contracts;

namespace PrivateAI.Knowledge.Application.FindPassages;

/// <summary>Use case "which passages are closest to this chat message", for the chat and the answer source picker.</summary>
public sealed class FindPassagesHandler(PassageSearch search, KnowledgeOptions options)
    : IQueryHandler<FindPassagesQuery, IReadOnlyList<KnowledgeSearchResult>>
{
    public async ValueTask<IReadOnlyList<KnowledgeSearchResult>> Handle(FindPassagesQuery query, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(query);
        ArgumentException.ThrowIfNullOrWhiteSpace(query.Message);

        // A chat message may be longer than a search question: its beginning says what it is about.
        var question = query.Message.Trim();
        return await search.FindAsync(
            question.Length > options.MaxQueryLength ? question[..options.MaxQueryLength] : question,
            options.DefaultSearchResults,
            cancellationToken);
    }
}
