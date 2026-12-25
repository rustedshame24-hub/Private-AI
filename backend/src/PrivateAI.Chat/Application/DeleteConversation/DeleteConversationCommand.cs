using Mediator;

namespace PrivateAI.Chat.Application.DeleteConversation;

/// <summary>The user deletes a conversation and all its messages. Answers <c>false</c> when there was no such conversation.</summary>
public sealed record DeleteConversationCommand(Guid ConversationId) : ICommand<bool>;
