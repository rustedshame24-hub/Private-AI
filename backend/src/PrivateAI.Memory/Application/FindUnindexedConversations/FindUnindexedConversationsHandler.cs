using Mediator;
using PrivateAI.Chat.Contracts;
using PrivateAI.SharedKernel.Search;

namespace PrivateAI.Memory.Application.FindUnindexedConversations;

/// <summary>Holds the index against the conversations there are. The index itself says what it has, so nothing has to be kept twice.</summary>
public sealed class FindUnindexedConversationsHandler(ISender sender, IConversationIndex index)
    : ICommandHandler<FindUnindexedConversationsCommand, IReadOnlyList<UnindexedConversation>>
{
    /// <exception cref="SearchIndexException">The index cannot be reached.</exception>
    public async ValueTask<IReadOnlyList<UnindexedConversation>> Handle(
        FindUnindexedConversationsCommand command, CancellationToken cancellationToken)
    {
        // The index first: a conversation that is deleted in between is then removed the next time, and none is removed that is there.
        var indexed = await index.ListVersionsAsync(cancellationToken);
        var saved = await sender.Send(new ConversationVersionsQuery(), cancellationToken);

        var gone = indexed.Keys.Except(saved.Select(conversation => conversation.ConversationId)).ToList();
        if (gone.Count > 0)
        {
            await index.RemoveAsync(gone, cancellationToken);
        }

        return
        [
            .. saved
                .Where(conversation => indexed.GetValueOrDefault(conversation.ConversationId) != conversation.Version)
                .Select(conversation => new UnindexedConversation(conversation.ConversationId, conversation.OwnerId, conversation.TenantId)),
        ];
    }
}
