namespace PrivateAI.Chat.Application;

/// <summary>A conversation was deleted while it was being summarised, so there is nothing to keep the summary with.</summary>
public sealed class ConversationDeletedException(Guid conversationId, Exception innerException)
    : Exception($"Conversation {conversationId} was deleted meanwhile.", innerException)
{
    public Guid ConversationId { get; } = conversationId;
}
