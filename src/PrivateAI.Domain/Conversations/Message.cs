namespace PrivateAI.Domain.Conversations;

/// <summary>One turn in a conversation, written by the user or by the model.</summary>
/// <remarks>Created only through <see cref="Conversation"/>, which enforces the turn rules.</remarks>
public sealed class Message
{
    // Used only by EF Core to rebuild messages read from the database.
    private Message()
    {
        Content = string.Empty;
    }

    internal Message(
        Guid conversationId,
        int sequence,
        MessageRole role,
        string content,
        string? model,
        GenerationStats? stats,
        DateTimeOffset createdAt)
    {
        Id = Guid.CreateVersion7(createdAt);
        ConversationId = conversationId;
        Sequence = sequence;
        Role = role;
        Content = content;
        Model = model;
        Stats = stats;
        CreatedAt = createdAt;
    }

    public Guid Id { get; private set; }

    public Guid ConversationId { get; private set; }

    /// <summary>Position in the conversation, starting at 0. Keeps the order exact even when timestamps tie.</summary>
    public int Sequence { get; private set; }

    public MessageRole Role { get; private set; }

    public string Content { get; private set; }

    /// <summary>Model that generated the reply; <c>null</c> for user messages.</summary>
    public string? Model { get; private set; }

    /// <summary>Speed and token counts of the reply; <c>null</c> for user messages.</summary>
    public GenerationStats? Stats { get; private set; }

    public DateTimeOffset CreatedAt { get; private set; }
}
