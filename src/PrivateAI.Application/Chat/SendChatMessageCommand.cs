namespace PrivateAI.Application.Chat;

/// <summary>The user sent a chat message.</summary>
/// <param name="ConversationId">Conversation to continue, or <c>null</c> to start a new one.</param>
/// <param name="Message">What the user typed. Validated by the handler, so it may be anything here.</param>
/// <param name="Model">Model to answer with, or <c>null</c> for the configured default.</param>
/// <param name="UseKnowledge">Answer from the uploaded documents ("Cari di dokumen") instead of the model's own knowledge.</param>
public sealed record SendChatMessageCommand(Guid? ConversationId, string? Message, string? Model, bool UseKnowledge = false, bool UseAttendance = false);
