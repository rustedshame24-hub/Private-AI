using PrivateAI.SharedKernel.Tools;

namespace PrivateAI.Chat.Application;

/// <summary>
/// Everything the model needs to write the next reply. Models are stateless, so
/// <see cref="Messages"/> must contain the whole conversation every time, not just the new question.
/// </summary>
public sealed record ChatRequest
{
    public ChatRequest(
        string model,
        IReadOnlyList<ChatTurn> messages,
        int? contextWindowTokens = null,
        IReadOnlyList<ChatTool>? tools = null,
        bool? think = null,
        double? temperature = null,
        ChatReplyChoice? choice = null)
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

        if (temperature is { } degree)
        {
            ArgumentOutOfRangeException.ThrowIfNegative(degree, nameof(temperature));
        }

        Model = model;
        Messages = messages;
        ContextWindowTokens = contextWindowTokens;
        Tools = tools;
        Think = think;
        Temperature = temperature;
        Choice = choice;
    }

    /// <summary>Tools the model may ask for in this reply; <c>null</c> when none are offered.</summary>
    public IReadOnlyList<ChatTool>? Tools { get; }

    /// <summary>The same request with other messages (the answer round after tools ran), offering <paramref name="tools"/>.</summary>
    internal ChatRequest Continue(IReadOnlyList<ChatTurn> messages, IReadOnlyList<ChatTool>? tools) =>
        new(Model, messages, ContextWindowTokens, tools, Think, Temperature) { MaxReplyTokens = MaxReplyTokens };

    /// <summary>Model name as known by the model server, for example "llama3.1:8b-instruct-q4_K_M".</summary>
    public string Model { get; }

    /// <summary>System instructions first, then the conversation, oldest message first.</summary>
    public IReadOnlyList<ChatTurn> Messages { get; }

    /// <summary>
    /// Tokens the model may see at once (prompt plus reply), which the messages were trimmed to fit;
    /// <c>null</c> to use the model server's own setting.
    /// </summary>
    public int? ContextWindowTokens { get; }

    /// <summary>
    /// Whether a model that can think (Qwen3) thinks before answering; <c>null</c> leaves it to the model server.
    /// The thinking itself is never part of the reply.
    /// </summary>
    public bool? Think { get; }

    /// <summary>How freely the model picks its words (0 = always the likeliest); <c>null</c> keeps the model's own.</summary>
    public double? Temperature { get; }

    /// <summary>
    /// The model is cut off after this many tokens, for a reply nobody is waiting to read whole; <c>null</c> to let it finish.
    /// </summary>
    public int? MaxReplyTokens { get; init; }

    /// <summary>
    /// When set, the model replies with one of a fixed list instead of free text; <c>null</c> for a normal reply.
    /// Not carried into <see cref="Continue"/>: an answer round after tools is always written.
    /// </summary>
    public ChatReplyChoice? Choice { get; }
}
