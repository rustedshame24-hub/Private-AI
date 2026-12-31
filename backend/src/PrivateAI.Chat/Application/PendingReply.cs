using PrivateAI.Chat.Domain;
using PrivateAI.SharedKernel.Chat;

namespace PrivateAI.Chat.Application;

/// <summary>
/// A question that is saved and waiting for its answer: what <c>SendChatMessageCommand</c> hands to
/// <c>WriteReplyCommand</c>. Both must be sent within one request, because the conversation is still loaded there and
/// the answer is added to it. Only <c>TryQuestionQuery</c> and
/// <c>AskQuestionQuery</c> make one of a question that is not saved.
/// </summary>
public sealed class PendingReply
{
    internal PendingReply(Conversation conversation, string model, SourceId? requestedSource)
    {
        Conversation = conversation;
        Model = model;
        RequestedSource = requestedSource;
        UserMessageId = conversation.Messages[^1].Id;
    }

    public Guid ConversationId => Conversation.Id;

    public string Title => Conversation.Title;

    public Guid UserMessageId { get; }

    /// <summary>The model that answers.</summary>
    public string Model { get; }

    internal Conversation Conversation { get; }

    /// <summary>The answer source the request named; <c>null</c> to let the model choose.</summary>
    internal SourceId? RequestedSource { get; }
}
