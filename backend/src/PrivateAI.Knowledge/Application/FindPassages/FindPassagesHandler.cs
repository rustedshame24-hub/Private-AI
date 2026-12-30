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
        message = message.Length > options.MaxQueryLength ? message[..options.MaxQueryLength] : message;
        var question = string.IsNullOrWhiteSpace(query.GoesOnFrom)
            ? message
            : $"{DocumentCodes.WithCodeOf(message, query.GoesOnFrom.Trim())} {message}";
        return new PassagesFound(question, await search.FindAsync(question, options.DefaultSearchResults, cancellationToken));
    }
}
