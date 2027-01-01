using PrivateAI.Chat.Domain;
using PrivateAI.SharedKernel.Identity;

namespace PrivateAI.Chat.Application.Summaries;

/// <summary>A conversation with messages no summary is about, and whose it is: it is summarised on their behalf.</summary>
public sealed record UnsummarisedConversation(Guid Id, UserId OwnerId, TenantId TenantId, DateTimeOffset LastMessageAt)
{
    public static UnsummarisedConversation From(Conversation conversation)
    {
        ArgumentNullException.ThrowIfNull(conversation);

        return new UnsummarisedConversation(conversation.Id, conversation.OwnerId, conversation.TenantId, conversation.UpdatedAt);
    }
}
