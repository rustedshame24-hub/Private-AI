namespace PrivateAI.Chat.Application.SendChatMessage;

/// <summary>
/// Result of <see cref="SendChatMessageCommand"/>. An unknown conversation is expected, so it is returned as a value
/// instead of thrown, and the caller must handle each case.
/// </summary>
public abstract record StartReplyOutcome;

/// <summary>The question is saved and the model is ready to answer.</summary>
public sealed record ReplyStarted(PendingReply Reply) : StartReplyOutcome;

/// <summary>The conversation to continue does not exist (anymore).</summary>
public sealed record ConversationNotFound(Guid ConversationId) : StartReplyOutcome;
