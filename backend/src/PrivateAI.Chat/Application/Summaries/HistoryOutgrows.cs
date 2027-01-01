using PrivateAI.Chat.Domain;
using PrivateAI.SharedKernel.Chat;

namespace PrivateAI.Chat.Application.Summaries;

/// <summary>Whether a conversation is about to outgrow what the model can see, so that a summary of its beginning is needed soon.</summary>
internal static class HistoryOutgrows
{
    /// <summary>
    /// Whether the next question may no longer fit: when the reply to this one is as long as it may be. Only the messages no summary
    /// is about count, next to that summary.
    /// </summary>
    public static bool Soon(Conversation conversation, ChatOptions options)
    {
        ArgumentNullException.ThrowIfNull(conversation);
        ArgumentNullException.ThrowIfNull(options);

        var open = conversation.Messages.TakeLast(conversation.NotSummarised).Sum(message => TokenEstimate.Of(message.Content));
        var summary = conversation.Summary is null ? 0 : SummaryNotes.MaxTokens;
        return TokenEstimate.Of(options.SystemPrompt) + summary + open + options.ReplyTokenReserve > options.HistoryTokenBudget;
    }
}
