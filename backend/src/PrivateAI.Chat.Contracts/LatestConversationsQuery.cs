using Mediator;

namespace PrivateAI.Chat.Contracts;

/// <summary>What did the current user talk about last? The latest first.</summary>
/// <param name="Except">A conversation to leave out, such as the one that is open.</param>
public sealed record LatestConversationsQuery(int Limit, Guid? Except = null) : IQuery<IReadOnlyList<LatestConversation>>;

public sealed record LatestConversation(Guid ConversationId, string Title, DateTimeOffset LastMessageAt);
