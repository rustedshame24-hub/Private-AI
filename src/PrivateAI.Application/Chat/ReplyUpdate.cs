using PrivateAI.Domain.Conversations;

namespace PrivateAI.Application.Chat;

/// <summary>Progress of a reply as the user should see it.</summary>
public abstract record ReplyUpdate;

/// <summary>The next piece of the reply text.</summary>
public sealed record ReplyText(string Text) : ReplyUpdate;

/// <summary>The reply is complete and saved; always the last update.</summary>
public sealed record ReplyFinished(Message AssistantMessage) : ReplyUpdate;
