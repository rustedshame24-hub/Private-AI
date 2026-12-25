using PrivateAI.SharedKernel.Chat;

namespace PrivateAI.Domain.Conversations;

/// <summary>One turn in a conversation, written by the user or by the model.</summary>
/// <remarks>Created only through <see cref="Conversation"/>, which enforces the turn rules.</remarks>
public sealed class Message
{
    /// <summary>Longest connector id (<see cref="AnswerConnector"/>): the id of a connector file, a short lowercase name.</summary>
    public const int MaxAnswerConnectorLength = 32;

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
        DateTimeOffset createdAt,
        IReadOnlyList<MessageSource>? sources,
        IReadOnlyList<MessageToolCall>? toolCalls,
        AnswerSource? answerSource,
        string? answerConnector)
    {
        Id = Guid.CreateVersion7(createdAt);
        ConversationId = conversationId;
        Sequence = sequence;
        Role = role;
        Content = content;
        Model = model;
        Stats = stats;
        CreatedAt = createdAt;
        Sources = sources;
        ToolCalls = toolCalls;
        AnswerSource = answerSource;
        AnswerConnector = answerConnector;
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

    /// <summary>
    /// Knowledge base passages a reply was based on, numbered like its citations; empty when the search found
    /// nothing; <c>null</c> for user messages and replies written without the knowledge base.
    /// </summary>
    public IReadOnlyList<MessageSource>? Sources { get; private set; }

    /// <summary>
    /// Tools the model used for a reply, in the order it called them; empty when tools were offered but not
    /// used; <c>null</c> for user messages and replies written without tools.
    /// </summary>
    public IReadOnlyList<MessageToolCall>? ToolCalls { get; private set; }

    /// <summary>
    /// Where a reply's answer came from, shown with the reply and given to the next question's answer source picker;
    /// <c>null</c> for user messages and replies saved before it was stored. It cannot be told from
    /// <see cref="Sources"/> and <see cref="ToolCalls"/>: tools offered but unused leave no trace of whose tools they were.
    /// </summary>
    public AnswerSource? AnswerSource { get; private set; }

    /// <summary>
    /// Which connector answered, when <see cref="AnswerSource"/> is <see cref="Conversations.AnswerSource.Connector"/>;
    /// <c>null</c> otherwise.
    /// </summary>
    public string? AnswerConnector { get; private set; }
}
