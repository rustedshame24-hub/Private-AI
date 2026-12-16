namespace PrivateAI.Application.Conversations;

/// <summary>
/// Two requests tried to add a message to the same conversation at the same moment, for example
/// the same chat open in two browser tabs. The first one wins; the second must reload and retry.
/// </summary>
public sealed class ConversationConflictException : Exception
{
    public ConversationConflictException(Guid conversationId, Exception innerException)
        : base($"Conversation {conversationId} was changed by another request. Reload it and try again.", innerException)
    {
        ConversationId = conversationId;
    }

    public Guid ConversationId { get; }
}
