using PrivateAI.SharedKernel.Chat;
using PrivateAI.SharedKernel.Identity;

namespace PrivateAI.Chat.Domain;

/// <summary>
/// A chat between the user and the model. This is the aggregate root: messages are only
/// added through it, so its rules (who may speak next, ordering, timestamps) always hold.
/// </summary>
public sealed class Conversation
{
    /// <summary>Longest title shown in the conversation list, including the ellipsis.</summary>
    public const int MaxTitleLength = 60;

    private readonly List<Message> _messages = [];

    private Conversation(Guid id, UserId ownerId, TenantId tenantId, string title, DateTimeOffset createdAt)
    {
        Id = id;
        OwnerId = ownerId;
        TenantId = tenantId;
        Title = title;
        CreatedAt = createdAt;
        UpdatedAt = createdAt;
    }

    public Guid Id { get; private set; }

    /// <summary>Who started it, and the only one who sees it. Never changes.</summary>
    public UserId OwnerId { get; private set; }

    public TenantId TenantId { get; private set; }

    public string Title { get; private set; }

    public DateTimeOffset CreatedAt { get; private set; }

    /// <summary>Time of the latest message; the conversation list is sorted by it.</summary>
    public DateTimeOffset UpdatedAt { get; private set; }

    public IReadOnlyList<Message> Messages => _messages.AsReadOnly();

    /// <summary>What the first messages were about; <c>null</c> as long as nobody summarised them.</summary>
    public HistorySummary? Summary { get; private set; }

    /// <summary>How many of the latest messages no summary is about.</summary>
    public int NotSummarised => _messages.Count - (Summary?.MessageCount ?? 0);

    /// <summary>Starts a conversation with the user's first message, which also becomes its title.</summary>
    /// <param name="owner">Who starts it.</param>
    /// <param name="tenant">The organisation it belongs to.</param>
    /// <param name="firstUserMessage">What the user typed; must not be blank.</param>
    /// <param name="now">Current time, passed in so the domain never reads the clock itself.</param>
    public static Conversation Start(UserId owner, TenantId tenant, string firstUserMessage, DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(owner);
        ArgumentNullException.ThrowIfNull(tenant);
        ArgumentException.ThrowIfNullOrWhiteSpace(firstUserMessage);

        var conversation = new Conversation(
            Guid.CreateVersion7(now),
            owner,
            tenant,
            ConversationTitle.FromFirstMessage(firstUserMessage, MaxTitleLength),
            now);
        conversation.AddUserMessage(firstUserMessage, now);
        return conversation;
    }

    /// <summary>Adds a user message. Allowed at any time, including right after another user message
    /// (the user retrying after the model failed to answer).</summary>
    public Message AddUserMessage(string content, DateTimeOffset now)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(content);

        return Append(MessageRole.User, content, model: null, stats: null, now);
    }

    /// <summary>
    /// Keeps what the latest message is answered as, so the message after it can go on from the whole question. Kept before
    /// the answer is written: a reply that was stopped can then be continued too.
    /// </summary>
    /// <param name="question">The message, completed so that it can be understood without the conversation.</param>
    /// <exception cref="InvalidOperationException">The latest message is a reply.</exception>
    public void AnswerLastMessageAs(string question)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(question);

        if (_messages[^1].Role != MessageRole.User)
        {
            throw new InvalidOperationException("Only a user message is answered as a question.");
        }

        _messages[^1].AnswerAs(question);
    }

    /// <summary>Records the model's reply. A reply always answers the latest user message.</summary>
    /// <param name="content">The reply text.</param>
    /// <param name="model">Model that wrote it.</param>
    /// <param name="stats">Speed and token counts.</param>
    /// <param name="now">When the reply was completed.</param>
    /// <param name="sources">
    /// Passages from the knowledge base the reply was based on, numbered 1, 2, 3 like its citations; empty when
    /// the search found nothing; <c>null</c> when the knowledge base was not used.
    /// </param>
    /// <param name="toolCalls">Tools the model used, in order; empty when offered but unused; <c>null</c> when none were offered.</param>
    /// <param name="answerSource">Where the answer came from; <c>null</c> when not known.</param>
    /// <param name="traceId">The id its work was logged with; <c>null</c> when it has none.</param>
    /// <param name="choices">What the user is asked to choose from; <c>null</c> when the reply is an answer.</param>
    /// <param name="check">What was found when the reply was held against its passages; <c>null</c> when it was not written from any.</param>
    /// <exception cref="InvalidOperationException">The latest message is already a reply.</exception>
    public Message AddAssistantMessage(
        string content,
        string model,
        GenerationStats stats,
        DateTimeOffset now,
        IReadOnlyList<MessageSource>? sources = null,
        IReadOnlyList<MessageToolCall>? toolCalls = null,
        SourceId? answerSource = null,
        string? traceId = null,
        IReadOnlyList<MessageChoice>? choices = null,
        MessageCheck? check = null,
        IReadOnlyList<EarlierConversation>? earlierConversations = null,
        NotesOfReply? notes = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(content);
        ArgumentException.ThrowIfNullOrWhiteSpace(model);
        ArgumentNullException.ThrowIfNull(stats);

        if (sources is not null && sources.Where((source, index) => source.Number != index + 1).Any())
        {
            throw new ArgumentException("Sources must be numbered 1, 2, 3, ... in order, like the citations.", nameof(sources));
        }

        if (earlierConversations is not null && earlierConversations.Where((conversation, index) => conversation.Number != index + 1).Any())
        {
            throw new ArgumentException("Conversations must be numbered 1, 2, 3, ... in order, like the citations.", nameof(earlierConversations));
        }

        if (choices is { Count: < 2 or > MessageChoice.Max })
        {
            throw new ArgumentException($"There must be 2 to {MessageChoice.Max} choices.", nameof(choices));
        }

        if (_messages[^1].Role != MessageRole.User)
        {
            throw new InvalidOperationException("The model can only reply to a user message.");
        }

        return Append(
            MessageRole.Assistant,
            content,
            model,
            stats,
            now,
            sources is null ? null : [.. sources],
            toolCalls is null ? null : [.. toolCalls],
            answerSource,
            traceId,
            choices is null ? null : [.. choices],
            check,
            earlierConversations is null ? null : [.. earlierConversations],
            notes);
    }

    /// <summary>Keeps how the latest question was answered, once: with its reply when there is one, or without when it failed.</summary>
    /// <exception cref="InvalidOperationException">The question has a trace already.</exception>
    public void TraceLastQuestion(AnswerTrace trace)
    {
        ArgumentNullException.ThrowIfNull(trace);

        _messages.FindLast(message => message.Role == MessageRole.User)!
            .TracedAs(trace, _messages[^1] is { Role: MessageRole.Assistant } reply ? reply : null);
    }

    /// <summary>Keeps what the user thinks of a reply, in place of what they thought before.</summary>
    /// <param name="messageId">The reply.</param>
    /// <param name="verdict">Whether it is right.</param>
    /// <param name="reason">What is wrong with it; <c>null</c> when it is right, or when the user did not say.</param>
    /// <param name="correction">What the answer should have been; blank is the same as <c>null</c>.</param>
    /// <param name="now">Current time.</param>
    /// <exception cref="InvalidOperationException">The conversation has no such message, or it is no answer.</exception>
    public void RateReply(Guid messageId, RatingVerdict verdict, RatingReason? reason, string? correction, DateTimeOffset now) =>
        Find(messageId).RatedAs(new MessageRating(verdict, reason, string.IsNullOrWhiteSpace(correction) ? null : correction.Trim(), now));

    /// <summary>Forgets what the user thought of a reply. Nothing happens when they had not said.</summary>
    /// <exception cref="InvalidOperationException">The conversation has no such message.</exception>
    public void TakeBackRating(Guid messageId) => Find(messageId).TakeBackRating();

    /// <summary>
    /// Keeps what the first messages were about, in place of an earlier summary. It is no activity: the conversation stays where it
    /// is in the list.
    /// </summary>
    /// <param name="messageCount">How many messages it is about, from the first; never fewer than the summary before it.</param>
    /// <param name="facts">What the user told, chose and decided; empty when they told nothing.</param>
    /// <param name="asked">What else was asked, the oldest first.</param>
    /// <param name="model">Model that wrote the facts; <c>null</c> exactly when there are none.</param>
    /// <param name="now">Current time.</param>
    public void SummariseFirst(int messageCount, string facts, IReadOnlyList<string> asked, string? model, DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(facts);
        ArgumentNullException.ThrowIfNull(asked);
        if (string.IsNullOrWhiteSpace(facts) != (model is null))
        {
            throw new ArgumentException("Facts have the model that wrote them, and without facts there is none.", nameof(model));
        }

        ArgumentOutOfRangeException.ThrowIfLessThan(messageCount, Summary?.MessageCount ?? 1);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(messageCount, _messages.Count);

        if (Summary is null)
        {
            Summary = new HistorySummary(Id, messageCount, facts.Trim(), asked, model, now);
        }
        else
        {
            Summary.Rewrite(messageCount, facts.Trim(), asked, model, now);
        }
    }

    /// <summary>
    /// The answer source of the latest reply: a short follow-up such as "bikin pie" usually continues it.
    /// <c>null</c> before the first reply, or when that reply was saved without one. One that only saved a note does not count.
    /// </summary>
    public SourceId? PreviousAnswerSource =>
        _messages.LastOrDefault(message => message.Role == MessageRole.Assistant && !message.IsAside)?.AnswerSource;

    private Message Find(Guid messageId) =>
        _messages.Find(message => message.Id == messageId)
        ?? throw new InvalidOperationException("The conversation has no such message.");

    private Message Append(
        MessageRole role,
        string content,
        string? model,
        GenerationStats? stats,
        DateTimeOffset now,
        IReadOnlyList<MessageSource>? sources = null,
        IReadOnlyList<MessageToolCall>? toolCalls = null,
        SourceId? answerSource = null,
        string? traceId = null,
        IReadOnlyList<MessageChoice>? choices = null,
        MessageCheck? check = null,
        IReadOnlyList<EarlierConversation>? earlierConversations = null,
        NotesOfReply? notes = null)
    {
        var message = new Message(
            Id, _messages.Count, role, content, model, stats, now, sources, toolCalls, answerSource, traceId, choices, check, earlierConversations, notes);
        _messages.Add(message);
        UpdatedAt = now;
        return message;
    }
}
