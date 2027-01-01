using Mediator;
using PrivateAI.Chat.Application.Summaries;

namespace PrivateAI.Chat.Application.ListUnsummarisedConversations;

/// <summary>Use case "the API starts and looks up which conversations to summarise".</summary>
public sealed class ListUnsummarisedConversationsHandler(IConversationReadOnlyRepository conversations)
    : IQueryHandler<ListUnsummarisedConversationsQuery, IReadOnlyList<UnsummarisedConversation>>
{
    public async ValueTask<IReadOnlyList<UnsummarisedConversation>> Handle(
        ListUnsummarisedConversationsQuery query, CancellationToken cancellationToken) =>
        await conversations.ListUnsummarisedAsync(cancellationToken);
}
