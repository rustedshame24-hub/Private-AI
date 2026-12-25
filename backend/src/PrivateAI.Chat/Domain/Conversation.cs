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
    /// <param name="answerConnector">
    /// Which connector answered: required when <paramref name="answerSource"/> is <see cref="AnswerSource.Connector"/>,
    /// and only then.
    /// </param>
    /// <exception cref="InvalidOperationException">The latest message is already a reply.</exception>
    public Message AddAssistantMessage(
        string content,
        string model,
        GenerationStats stats,
        DateTimeOffset now,
        IReadOnlyList<MessageSource>? sources = null,
        IReadOnlyList<MessageToolCall>? toolCalls = null,
        AnswerSource? answerSource = null,
        string? answerConnector = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(content);
        ArgumentException.ThrowIfNullOrWhiteSpace(model);
        ArgumentNullException.ThrowIfNull(stats);

        if (sources is not null && sources.Where((source, index) => source.Number != index + 1).Any())
        {
            throw new ArgumentException("Sources must be numbered 1, 2, 3, ... in order, like the citations.", nameof(sources));
        }

        if ((answerSource == AnswerSource.Connector) != (answerConnector is not null))
        {
            throw new ArgumentException("A connector goes with the Connector answer source, and only with it.", nameof(answerConnector));
        }

        if (answerConnector is not null
            && (string.IsNullOrWhiteSpace(answerConnector) || answerConnector.Length > Message.MaxAnswerConnectorLength))
        {
            throw new ArgumentException(
                $"A connector id is not blank and has at most {Message.MaxAnswerConnectorLength} characters.", nameof(answerConnector));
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
            answerConnector);
    }

    /// <summary>
    /// The answer source of the latest reply: a short follow-up such as "bikin pie" usually continues it.
    /// <c>null</c> before the first reply, or when that reply was saved without one.
    /// </summary>
    public AnswerSource? PreviousAnswerSource => LatestReply?.AnswerSource;

    /// <summary>The connector of the latest reply, when its answer source was a connector; <c>null</c> otherwise.</summary>
    public string? PreviousAnswerConnector => LatestReply?.AnswerConnector;

    private Message? LatestReply => _messages.LastOrDefault(message => message.Role == MessageRole.Assistant);

    private Message Append(
        MessageRole role,
        string content,
        string? model,
        GenerationStats? stats,
        DateTimeOffset now,
        IReadOnlyList<MessageSource>? sources = null,
        IReadOnlyList<MessageToolCall>? toolCalls = null,
        AnswerSource? answerSource = null,
        string? answerConnector = null)
    {
        var message = new Message(Id, _messages.Count, role, content, model, stats, now, sources, toolCalls, answerSource, answerConnector);
        _messages.Add(message);
        UpdatedAt = now;
        return message;
    }
}
