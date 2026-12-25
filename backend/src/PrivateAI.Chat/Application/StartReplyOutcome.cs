namespace PrivateAI.Chat.Application;

/// <summary>
/// Result of <see cref="SendChatMessageHandler.StartAsync"/>. Expected problems (bad input, unknown
/// conversation) are returned as values instead of thrown, so the caller must handle each case.
/// </summary>
public abstract record StartReplyOutcome;

/// <summary>The question is saved and the model is ready to answer.</summary>
public sealed record ReplyStarted(PendingReply Reply) : StartReplyOutcome;

/// <summary>The conversation to continue does not exist (anymore).</summary>
public sealed record ConversationNotFound(Guid ConversationId) : StartReplyOutcome;

/// <summary>The input was rejected; nothing was saved and the model was not asked.</summary>
/// <param name="Field">Request field at fault, for example "message" or "model".</param>
/// <param name="Error">Explanation the user can act on.</param>
public sealed record InvalidChatInput(string Field, string Error) : StartReplyOutcome;
