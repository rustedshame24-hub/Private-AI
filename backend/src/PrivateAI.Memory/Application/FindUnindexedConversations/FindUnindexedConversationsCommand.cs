using Mediator;
using PrivateAI.SharedKernel.Identity;

namespace PrivateAI.Memory.Application.FindUnindexedConversations;

/// <summary>
/// Which conversations changed since they were indexed, or never were? The latest first, of every user: each is then indexed as its
/// owner. Those in the index that no longer exist are removed from it. An index that was lost is so made again.
/// </summary>
public sealed record FindUnindexedConversationsCommand : ICommand<IReadOnlyList<UnindexedConversation>>;

public sealed record UnindexedConversation(Guid Id, UserId OwnerId, TenantId TenantId);
