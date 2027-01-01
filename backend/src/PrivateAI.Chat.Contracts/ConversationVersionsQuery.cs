using Mediator;
using PrivateAI.SharedKernel.Identity;

namespace PrivateAI.Chat.Contracts;

/// <summary>
/// Which conversations are there, and what does each say by now? Of every user: for background work that keeps something up to
/// date with them, which then reads each one as its owner. Never for an answer.
/// </summary>
public sealed record ConversationVersionsQuery : IQuery<IReadOnlyList<ConversationVersion>>;

/// <param name="Version">Another one as soon as <see cref="ConversationTopicsQuery"/> may say something else.</param>
public sealed record ConversationVersion(Guid ConversationId, UserId OwnerId, TenantId TenantId, string Version);
