namespace PrivateAI.Application.Chat;

/// <summary>
/// Everything the model needs to write the next reply. Models are stateless, so
/// <see cref="Messages"/> must contain the whole conversation every time, not just the new question.
/// </summary>
public sealed record ChatRequest
{
    public ChatRequest(
        string model, IReadOnlyList<ChatTurn> messages, int? contextWindowTokens = null, IReadOnlyList<ChatTool>? tools = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(model);
        ArgumentNullException.ThrowIfNull(messages);
        if (messages.Count == 0)
        {
            throw new ArgumentException("A chat request needs at least one message.", nameof(messages));
        }

        if (contextWindowTokens is { } tokens)
        {
            ArgumentOutOfRangeException.ThrowIfNegativeOrZero(tokens, nameof(contextWindowTokens));
        }

        Model = model;
        Messages = messages;
        ContextWindowTokens = contextWindowTokens;
        Tools = tools;
    }

    /// <summary>Tools the model may ask for in this reply; <c>null</c> when none are offered.</summary>
    public IReadOnlyList<ChatTool>? Tools { get; }

    /// <summary>The same request with other messages (the answer round after tools ran), offering <paramref name="tools"/>.</summary>
    internal ChatRequest Continue(IReadOnlyList<ChatTurn> messages, IReadOnlyList<ChatTool>? tools) =>
        new(Model, messages, ContextWindowTokens, tools);

    /// <summary>Model name as known by the model server, for example "llama3.1:8b-instruct-q4_K_M".</summary>
    public string Model { get; }

    /// <summary>System instructions first, then the conversation, oldest message first.</summary>
    public IReadOnlyList<ChatTurn> Messages { get; }

    /// <summary>
    /// Tokens the model may see at once (prompt plus reply), which the messages were trimmed to fit;
    /// <c>null</c> to use the model server's own setting.
    /// </summary>
    public int? ContextWindowTokens { get; }
}
