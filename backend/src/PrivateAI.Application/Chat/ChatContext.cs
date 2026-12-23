using PrivateAI.Domain.Conversations;

namespace PrivateAI.Application.Chat;

/// <summary>
/// Builds what the model sees: the system prompt, then as much recent history as fits its
/// context window. Older messages are left out first, so long chats keep working; the model
/// simply "forgets" their beginning.
/// </summary>
public static class ChatContext
{
    // Rough rule for Llama 3's tokenizer: about 3 characters per token for Indonesian or mixed text
    // (English alone is closer to 4). Overestimating is safer than overflowing the window.
    private const double CharactersPerToken = 3.0;

    // Chat-template markers the model server adds around every message.
    private const int TokensPerMessage = 4;

    /// <param name="systemPrompt">Instructions placed before the conversation.</param>
    /// <param name="history">The whole conversation, oldest message first, ending with the new question.</param>
    /// <param name="tokenBudget">Tokens available for system prompt plus history.</param>
    public static IReadOnlyList<ChatTurn> Build(string systemPrompt, IReadOnlyList<Message> history, int tokenBudget)
    {
        ArgumentNullException.ThrowIfNull(systemPrompt);
        ArgumentNullException.ThrowIfNull(history);

        var remaining = tokenBudget - EstimateTokens(systemPrompt);
        var newestFirst = new List<ChatTurn>();

        for (var index = history.Count - 1; index >= 0; index--)
        {
            var message = history[index];
            var cost = EstimateTokens(message.Content);
            var isNewQuestion = index == history.Count - 1;

            // Stop at the first message that does not fit, so the history never has a gap.
            // The new question is always sent: without it there is nothing to answer.
            if (cost > remaining && !isNewQuestion)
            {
                break;
            }

            newestFirst.Add(new ChatTurn(ToChatRole(message.Role), message.Content));
            remaining -= cost;
        }

        newestFirst.Reverse();
        return [new ChatTurn(ChatRole.System, systemPrompt), .. newestFirst];
    }

    /// <summary>Rough token count of one message, shared with <see cref="KnowledgeContext"/>.</summary>
    internal static int EstimateTokens(string text) =>
        (int)Math.Ceiling(text.Length / CharactersPerToken) + TokensPerMessage;

    private static ChatRole ToChatRole(MessageRole role) => role switch
    {
        MessageRole.User => ChatRole.User,
        MessageRole.Assistant => ChatRole.Assistant,
        _ => throw new ArgumentOutOfRangeException(nameof(role), role, "Unknown message role."),
    };
}
