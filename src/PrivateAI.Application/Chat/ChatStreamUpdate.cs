using PrivateAI.Domain.Conversations;

namespace PrivateAI.Application.Chat;

/// <summary>Something the model produced while streaming a reply.</summary>
public abstract record ChatStreamUpdate;

/// <summary>The next piece of reply text, usually a word or part of a word.</summary>
public sealed record ChatTextDelta(string Text) : ChatStreamUpdate;

/// <summary>The reply is finished; always the last update of a successful stream.</summary>
public sealed record ChatCompleted(GenerationStats Stats) : ChatStreamUpdate;
