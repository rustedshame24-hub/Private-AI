using Mediator;
using PrivateAI.Chat.Contracts;

namespace PrivateAI.Chat.Application.ListLatestConversations;

/// <summary>Tells another module which conversations the user had last.</summary>
public sealed class ListLatestConversationsHandler(IConversationReadOnlyRepository repository)
    : IQueryHandler<LatestConversationsQuery, IReadOnlyList<LatestConversation>>
{
    public async ValueTask<IReadOnlyList<LatestConversation>> Handle(LatestConversationsQuery query, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(query);

        return
        [
            .. (await repository.ListAsync(query.Limit + 1, cancellationToken))
                .Where(conversation => conversation.Id != query.Except)
                .Take(query.Limit)
                .Select(conversation => new LatestConversation(conversation.Id, conversation.Title, conversation.UpdatedAt)),
        ];
    }
}
