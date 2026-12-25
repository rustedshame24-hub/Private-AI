using PrivateAI.Domain.Conversations;
using PrivateAI.SharedKernel.Chat;

namespace PrivateAI.Application.Chat;

/// <summary>
/// Builds what the model sees: the system prompt, then as much recent history as fits its
/// context window. Older messages are left out first, so long chats keep working; the model
/// simply "forgets" their beginning.
/// </summary>
public static class ChatContext
{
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
    internal static int EstimateTokens(string text) => TokenEstimate.Of(text);

    private static ChatRole ToChatRole(MessageRole role) => role switch
    {
        MessageRole.User => ChatRole.User,
        MessageRole.Assistant => ChatRole.Assistant,
        _ => throw new ArgumentOutOfRangeException(nameof(role), role, "Unknown message role."),
    };
}
