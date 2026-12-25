using Mediator;
using PrivateAI.Sources.Connectors;

namespace PrivateAI.Chat.Application.GetConversation;

/// <summary>Use case "the user opens a conversation".</summary>
public sealed class GetConversationHandler(IConversationReadOnlyRepository conversations, IConnectorRegistry connectors)
    : IQueryHandler<GetConversationQuery, ConversationDetails?>
{
    public async ValueTask<ConversationDetails?> Handle(GetConversationQuery query, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(query);

        var conversation = await conversations.GetAsync(query.ConversationId, cancellationToken);
        return conversation is null
            ? null
            : new ConversationDetails(
                conversation.Id,
                conversation.Title,
                conversation.CreatedAt,
                conversation.UpdatedAt,
                [
                    .. conversation.Messages.Select(message => new MessageDetails(
                        message, AnswerSourceLabels.Of(message.AnswerSource, message.AnswerConnector, connectors.Sources))),
                ]);
    }
}
