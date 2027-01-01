using Mediator;
using PrivateAI.Chat.Application.Summaries;

namespace PrivateAI.Chat.Application.ListUnsummarisedConversations;

/// <summary>
/// Which conversations have messages no summary is about, the latest first? Of every user. The background worker asks when the
/// API starts, so what was planned before a restart, and conversations from before there were summaries, are not forgotten.
/// </summary>
public sealed record ListUnsummarisedConversationsQuery : IQuery<IReadOnlyList<UnsummarisedConversation>>;
