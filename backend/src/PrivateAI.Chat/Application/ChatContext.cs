using PrivateAI.Chat.Application.Summaries;
using PrivateAI.Chat.Domain;
using PrivateAI.SharedKernel.Chat;

namespace PrivateAI.Chat.Application;

/// <param name="Turns">The system prompt, then the messages that fit.</param>
/// <param name="SummarisedMessages">How many messages the summary in the system prompt is about; <c>null</c> without one.</param>
public sealed record SentHistory(IReadOnlyList<ChatTurn> Turns, int? SummarisedMessages);

/// <summary>
/// Builds what the model sees: the system prompt, then as much recent history as fits its context window. Older messages are left
/// out first, so long chats keep working. A summary of them goes in their place when there is one; without it the model simply
/// "forgets" their beginning.
/// </summary>
public static class ChatContext
{
    /// <param name="systemPrompt">Instructions placed before the conversation.</param>
    /// <param name="history">The whole conversation, oldest message first, ending with the new question.</param>
    /// <param name="tokenBudget">Tokens available for system prompt plus history.</param>
    /// <param name="question">What the new question is sent as; <c>null</c> to send it as typed.</param>
    /// <param name="summary">What the first messages were about; only used when not all of them fit.</param>
    public static SentHistory Build(
        string systemPrompt, IReadOnlyList<Message> history, int tokenBudget, string? question = null, HistorySummary? summary = null)
    {
        ArgumentNullException.ThrowIfNull(systemPrompt);
        ArgumentNullException.ThrowIfNull(history);

        var turns = Fitting(systemPrompt, history, tokenBudget, question);
        if (summary is null || turns.Count == history.Count + 1 || SummaryNotes.Write(summary) is not { } notes)
        {
            return new SentHistory(turns, SummarisedMessages: null);
        }

        var withSummary = $"{systemPrompt}\n\n{notes}";
        return EstimateTokens(withSummary) + EstimateTokens(question ?? history[^1].Content) > tokenBudget
            ? new SentHistory(turns, SummarisedMessages: null)
            : new SentHistory(Fitting(withSummary, history, tokenBudget, question), summary.MessageCount);
    }

    /// <summary>Rough token count of one message, shared with the answer sources.</summary>
    internal static int EstimateTokens(string text) => TokenEstimate.Of(text);

    private static List<ChatTurn> Fitting(string systemPrompt, IReadOnlyList<Message> history, int tokenBudget, string? question)
    {
        var remaining = tokenBudget - EstimateTokens(systemPrompt);
        var newestFirst = new List<ChatTurn>();

        for (var index = history.Count - 1; index >= 0; index--)
        {
            var message = history[index];
            var isNewQuestion = index == history.Count - 1;
            var content = isNewQuestion && question is not null ? question : message.Content;
            var cost = EstimateTokens(content);

            // Stop at the first message that does not fit, so the history never has a gap.
            // The new question is always sent: without it there is nothing to answer.
            if (cost > remaining && !isNewQuestion)
            {
                break;
            }

            newestFirst.Add(new ChatTurn(ToChatRole(message.Role), content));
            remaining -= cost;
        }

        newestFirst.Reverse();
        return [new ChatTurn(ChatRole.System, systemPrompt), .. newestFirst];
    }

    private static ChatRole ToChatRole(MessageRole role) => role switch
    {
        MessageRole.User => ChatRole.User,
        MessageRole.Assistant => ChatRole.Assistant,
        _ => throw new ArgumentOutOfRangeException(nameof(role), role, "Unknown message role."),
    };
}
