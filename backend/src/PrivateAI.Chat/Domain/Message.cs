using PrivateAI.SharedKernel.Chat;

namespace PrivateAI.Chat.Domain;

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
        DateTimeOffset createdAt,
        IReadOnlyList<MessageSource>? sources,
        IReadOnlyList<MessageToolCall>? toolCalls,
        SourceId? answerSource,
        string? traceId,
        IReadOnlyList<MessageChoice>? choices,
        MessageCheck? check,
        IReadOnlyList<EarlierConversation>? earlierConversations,
        NotesOfReply? notes)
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
        TraceId = traceId;
        Choices = choices;
        Check = check;
        EarlierConversations = earlierConversations;
        Notes = notes;
    }

    public Guid Id { get; private set; }

    public Guid ConversationId { get; private set; }

    /// <summary>Position in the conversation, starting at 0. Keeps the order exact even when timestamps tie.</summary>
    public int Sequence { get; private set; }

    public MessageRole Role { get; private set; }

    public string Content { get; private set; }

    /// <summary>
    /// What a user message was answered as, when its own words do not say it all: "kalau rak B?" as "pesanan rak B minggu
    /// lalu". <c>null</c> when it was answered as typed, and for replies.
    /// </summary>
    public string? StandaloneQuestion { get; private set; }

    /// <summary>What was asked, in words that can be understood without the conversation as far as they are known.</summary>
    public string Question => StandaloneQuestion ?? Content;

    /// <summary>Model that generated the reply; <c>null</c> for user messages.</summary>
    public string? Model { get; private set; }

    /// <summary>Speed and token counts of the reply; <c>null</c> for user messages.</summary>
    public GenerationStats? Stats { get; private set; }

    public DateTimeOffset CreatedAt { get; private set; }

    /// <summary>The user's date when it was written.</summary>
    public DateOnly DayIn(TimeZoneInfo timeZone) => DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(CreatedAt, timeZone).DateTime);

    /// <summary>
    /// Knowledge base passages a reply was based on, numbered like its citations; empty when the search found
    /// nothing; <c>null</c> for user messages and replies written without the knowledge base.
    /// </summary>
    public IReadOnlyList<MessageSource>? Sources { get; private set; }

    /// <summary>
    /// Earlier conversations a reply refers to, numbered like its citations; empty when they were searched and none was found;
    /// <c>null</c> for user messages and replies about anything else.
    /// </summary>
    public IReadOnlyList<EarlierConversation>? EarlierConversations { get; private set; }

    /// <summary>
    /// What a reply has to do with the notes of the user; <c>null</c> for user messages, and for replies that have nothing to do with
    /// one. A note may have been changed or deleted since.
    /// </summary>
    public NotesOfReply? Notes { get; private set; }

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
    public SourceId? AnswerSource { get; private set; }

    /// <summary>
    /// The id everything done for a reply was logged with, so the log can be searched for an answer that went wrong;
    /// <c>null</c> for user messages and replies saved before it was stored.
    /// </summary>
    public string? TraceId { get; private set; }

    /// <summary>
    /// The questions a reply asks the user to choose from, as their message could mean each of them; <c>null</c> for any other
    /// message. The letter of one is only understood in the message right after it.
    /// </summary>
    public IReadOnlyList<MessageChoice>? Choices { get; private set; }

    /// <summary>
    /// What code found when it held a reply against the passages or conversations it was written from; <c>null</c> for a reply that
    /// was not written from any, for user messages, and for replies saved before it was checked.
    /// </summary>
    public MessageCheck? Check { get; private set; }

    /// <summary>
    /// How the question was answered, or why it was not; <c>null</c> for replies, for questions asked before it was kept, and unless it
    /// was loaded on purpose: the chat does not show it.
    /// </summary>
    public AnswerTrace? Trace { get; private set; }

    /// <summary>What the user thinks of a reply; <c>null</c> when they have not said, and for user messages.</summary>
    public MessageRating? Rating { get; private set; }

    /// <summary>Whether it is an answer, which can be right or wrong. A question back to the user is not, and neither is that a note was saved.</summary>
    public bool CanBeRated => Role == MessageRole.Assistant && Choices is null && !IsAside;

    /// <summary>
    /// Whether a reply only says what was done with a note. The message after it goes on from what was talked about before: "kalau
    /// minggu lalu?" after a question about data and "ingat ini: ..." is still about that data.
    /// </summary>
    public bool IsAside => Notes is { Read.Count: 0 };

    /// <summary>Keeps what the message is answered as; its own words are not kept twice.</summary>
    internal void AnswerAs(string question) => StandaloneQuestion = question == Content ? null : question;

    internal void TracedAs(AnswerTrace trace, Message? reply)
    {
        if (Trace is not null)
        {
            throw new InvalidOperationException("The question has a trace already.");
        }

        trace.BelongsTo(this, reply);
        Trace = trace;
    }

    internal void RatedAs(MessageRating rating)
    {
        if (!CanBeRated)
        {
            throw new InvalidOperationException("Only an answer can be rated.");
        }

        if (!rating.SaysTheSameAs(Rating))
        {
            Rating = rating;
        }
    }

    internal void TakeBackRating() => Rating = null;
}
