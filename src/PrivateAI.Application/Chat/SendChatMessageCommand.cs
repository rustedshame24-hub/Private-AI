namespace PrivateAI.Application.Chat;

/// <summary>The user sent a chat message.</summary>
/// <param name="ConversationId">Conversation to continue, or <c>null</c> to start a new one.</param>
/// <param name="Message">What the user typed. Validated by the handler, so it may be anything here.</param>
/// <param name="Model">Model to answer with, or <c>null</c> for the configured default.</param>
/// <param name="UseKnowledge">Answer from the uploaded documents ("Dokumen") instead of the model's own knowledge.</param>
/// <param name="UseAttendance">Let the model look up attendance in the HR system ("Absensi").</param>
/// <param name="UseEmployees">Let the model look up the employees in the HR system ("Karyawan"). At most one of the three.</param>
public sealed record SendChatMessageCommand(
    Guid? ConversationId, string? Message, string? Model, bool UseKnowledge = false, bool UseAttendance = false, bool UseEmployees = false);
