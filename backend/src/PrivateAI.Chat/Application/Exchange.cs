using PrivateAI.Chat.Domain;
using PrivateAI.SharedKernel.Chat;
using PrivateAI.SharedKernel.Questions;

namespace PrivateAI.Chat.Application;

/// <param name="Reply"><c>null</c> for a question that failed, or is not answered yet.</param>
internal sealed record Exchange(Message Question, Message? Reply)
{
    /// <summary>Whether there is nothing in it to go back to: a greeting, or a question back, which the next message answers.</summary>
    public bool SaysNothing => Reply?.Choices is not null || SmallTalk.Is(Question.Content);

    /// <summary>Whether it only looked back at other conversations. Those are what to go back to, not this.</summary>
    public bool LooksBack => Reply?.EarlierConversations is not null;

    public static IEnumerable<Exchange> Of(IReadOnlyList<Message> messages)
    {
        ArgumentNullException.ThrowIfNull(messages);

        for (var index = 0; index < messages.Count; index++)
        {
            // A question that failed has no answer, and another question comes right after it.
            var hasReply = index + 1 < messages.Count && messages[index + 1].Role == MessageRole.Assistant;
            yield return new Exchange(messages[index], hasReply ? messages[index + 1] : null);
            index += hasReply ? 1 : 0;
        }
    }

    /// <summary>
    /// The name of the system or the documents that answered; <c>null</c> when the model did by itself, or nothing did. Also when a note
    /// was saved: what the user wanted to be remembered is something they told.
    /// </summary>
    public string? AnsweredFrom(AnswerSources sources)
    {
        ArgumentNullException.ThrowIfNull(sources);

        return Reply is null || IsPlain(Reply, sources) ? null : sources.LabelOf(Reply.AnswerSource) ?? "";
    }

    /// <summary>Whether the model answered by itself. Of a reply saved before its source was, what it used tells.</summary>
    private static bool IsPlain(Message reply, AnswerSources sources) =>
        reply.IsAside || (reply.AnswerSource is { } source ? source == sources.PlainChat.Info.Id : reply is { Sources: null, ToolCalls: null });
}
