using Mediator;
using PrivateAI.Knowledge.Contracts;

namespace PrivateAI.Knowledge.Application.FindPassages;

/// <summary>Use case "which passages answer this chat message", for the chat and the answer source picker.</summary>
public sealed class FindPassagesHandler(PassageSearch search, KnowledgeOptions options)
    : IQueryHandler<FindPassagesQuery, PassagesFound>
{
    public async ValueTask<PassagesFound> Handle(FindPassagesQuery query, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(query);
        ArgumentException.ThrowIfNullOrWhiteSpace(query.Message);

        // A chat message may be longer than a search question: its beginning says what it is about.
        var message = query.Message.Trim();
        var searched = message.Length > options.MaxQueryLength ? message[..options.MaxQueryLength] : message;
        var earlier = string.IsNullOrWhiteSpace(query.GoesOnFrom) ? "" : $"{DocumentCodes.WithCodeOf(searched, query.GoesOnFrom.Trim())} ";
        var found = await search.FindAsync($"{earlier}{searched}", options.DefaultSearchResults, cancellationToken);
        return new PassagesFound($"{earlier}{message}", found.Passages) { MissingCodes = found.MissingCodes };
    }
}
