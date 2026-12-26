using PrivateAI.SharedKernel.Messaging;

namespace PrivateAI.Chat.Application.ListConversations;

/// <summary>The limit every list shares.</summary>
public sealed class ListConversationsValidator : IInputValidator<ListConversationsQuery>
{
    public InvalidInput? Validate(ListConversationsQuery message)
    {
        ArgumentNullException.ThrowIfNull(message);

        return ListLimit.Validate(message.Limit);
    }
}
