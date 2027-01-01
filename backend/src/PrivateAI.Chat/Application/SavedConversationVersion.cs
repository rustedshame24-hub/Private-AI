using System.Globalization;
using PrivateAI.Chat.Contracts;
using PrivateAI.Chat.Domain;
using PrivateAI.SharedKernel.Identity;

namespace PrivateAI.Chat.Application;

/// <summary>
/// How much a conversation says by now. Messages are only ever added, and a summary only ever covers more of them, so the two
/// counts tell whether anything changed.
/// </summary>
public sealed record SavedConversationVersion(Guid ConversationId, UserId OwnerId, TenantId TenantId, int Messages, int Summarised)
{
    public string Version => string.Create(CultureInfo.InvariantCulture, $"{Messages}/{Summarised}");

    public static SavedConversationVersion Of(Conversation conversation)
    {
        ArgumentNullException.ThrowIfNull(conversation);

        return new SavedConversationVersion(
            conversation.Id, conversation.OwnerId, conversation.TenantId, conversation.Messages.Count, conversation.Summary?.MessageCount ?? 0);
    }
}
