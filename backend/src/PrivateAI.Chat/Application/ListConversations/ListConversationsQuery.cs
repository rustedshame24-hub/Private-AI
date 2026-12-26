using Mediator;
using PrivateAI.SharedKernel.Messaging;

namespace PrivateAI.Chat.Application.ListConversations;

/// <summary>Which conversations are there? Most recently updated first, without their messages.</summary>
/// <param name="Limit">Most conversations to return; <c>null</c> for <see cref="ListLimit.Default"/>.</param>
public sealed record ListConversationsQuery(int? Limit) : IQuery<Validated<IReadOnlyList<ConversationSummary>>>;
