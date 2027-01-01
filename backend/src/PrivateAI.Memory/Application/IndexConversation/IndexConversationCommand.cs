using Mediator;

namespace PrivateAI.Memory.Application.IndexConversation;

/// <summary>
/// Makes a conversation of the current user findable as it is now; one that is gone is no longer found. Answers with the number of
/// topics it can be found by.
/// </summary>
public sealed record IndexConversationCommand(Guid ConversationId) : ICommand<int>;
