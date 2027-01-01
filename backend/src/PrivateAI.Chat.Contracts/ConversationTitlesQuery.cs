using Mediator;

namespace PrivateAI.Chat.Contracts;

/// <summary>What are these conversations called? One that does not exist, or is not the current user's, is not in the answer.</summary>
public sealed record ConversationTitlesQuery(IReadOnlyCollection<Guid> ConversationIds) : IQuery<IReadOnlyDictionary<Guid, string>>;
