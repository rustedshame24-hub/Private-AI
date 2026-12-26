using Mediator;
using PrivateAI.SharedKernel.Messaging;

namespace PrivateAI.Chat.Application.SendChatMessage;

/// <summary>The user sent a chat message.</summary>
/// <param name="ConversationId">Conversation to continue, or <c>null</c> to start a new one.</param>
/// <param name="Message">What the user typed. Checked before the handler runs, so it may be anything here.</param>
/// <param name="Model">Model to answer with, or <c>null</c> for the configured default.</param>
/// <param name="Source">
/// Where the answer comes from: "auto" (also when <c>null</c>) lets the model choose; an answer source's id, such as
/// "chat", chooses it without asking the model.
/// </param>
public sealed record SendChatMessageCommand(
    Guid? ConversationId,
    string? Message,
    string? Model,
    string? Source = null) : ICommand<Validated<StartReplyOutcome>>;
