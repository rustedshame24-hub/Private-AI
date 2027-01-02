using Mediator;
using PrivateAI.Chat.Domain;

namespace PrivateAI.Chat.Application.GetConversation;

/// <summary>Use case "the user opens a conversation".</summary>
public sealed class GetConversationHandler(IConversationReadOnlyRepository conversations, AnswerSources sources, TimeProvider clock)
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
                [.. conversation.Messages.Select(Details)]);
    }

    private MessageDetails Details(Message message)
    {
        var askedOn = DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(message.CreatedAt, clock.LocalTimeZone).DateTime);
        return new MessageDetails(
            message,
            sources.LabelOf(message.AnswerSource),
            message.ToolCalls is null ? null : [.. message.ToolCalls.Select(toolCall => sources.Show(message.AnswerSource, toolCall, askedOn))]);
    }
}
