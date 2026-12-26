using Mediator;
using PrivateAI.SharedKernel.Messaging;

namespace PrivateAI.Chat.Application.ListConversations;

/// <summary>Use case "the user looks at the list of conversations".</summary>
public sealed class ListConversationsHandler(IConversationReadOnlyRepository conversations)
    : IQueryHandler<ListConversationsQuery, Validated<IReadOnlyList<ConversationSummary>>>
{
    public async ValueTask<Validated<IReadOnlyList<ConversationSummary>>> Handle(
        ListConversationsQuery query, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(query);

        return Validated.Accept(await conversations.ListAsync(query.Limit ?? ListLimit.Default, cancellationToken));
    }
}
