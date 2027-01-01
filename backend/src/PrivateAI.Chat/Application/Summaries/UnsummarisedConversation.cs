using PrivateAI.Chat.Domain;
using PrivateAI.SharedKernel.Identity;

namespace PrivateAI.Chat.Application.Summaries;

/// <summary>A conversation that changed since it was summarised or indexed, and whose it is: the work is done on their behalf.</summary>
public sealed record UnsummarisedConversation(Guid Id, UserId OwnerId, TenantId TenantId, DateTimeOffset LastMessageAt)
{
    public static UnsummarisedConversation From(Conversation conversation)
    {
        ArgumentNullException.ThrowIfNull(conversation);

        return new UnsummarisedConversation(conversation.Id, conversation.OwnerId, conversation.TenantId, conversation.UpdatedAt);
    }
}
