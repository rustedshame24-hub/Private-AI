using Mediator;
using PrivateAI.SharedKernel.Messaging;

namespace PrivateAI.Chat.Application.SendChatMessage;

/// <summary>The user sent a chat message.</summary>
/// <param name="ConversationId">Conversation to continue, or <c>null</c> to start a new one.</param>
/// <param name="Message">What the user typed. Checked before the handler runs, so it may be anything here.</param>
/// <param name="Model">Model to answer with, or <c>null</c> for the configured default.</param>
/// <param name="UseKnowledge">Older way to choose the documents; the same as <paramref name="Source"/> "documents".</param>
/// <param name="UseAttendance">Older way to choose attendance; the same as <paramref name="Source"/> "attendance".</param>
/// <param name="UseEmployees">Older way to choose the employees; the same as <paramref name="Source"/> "employees". At most one of the three.</param>
/// <param name="Source">
/// Where the answer comes from: "auto" (the default, also when <c>null</c> and no flag is set) lets the model choose;
/// "chat", "documents", "attendance" or "employees" choose it without asking the model.
/// </param>
public sealed record SendChatMessageCommand(
    Guid? ConversationId,
    string? Message,
    string? Model,
    bool UseKnowledge = false,
    bool UseAttendance = false,
    bool UseEmployees = false,
    string? Source = null) : ICommand<Validated<StartReplyOutcome>>;
