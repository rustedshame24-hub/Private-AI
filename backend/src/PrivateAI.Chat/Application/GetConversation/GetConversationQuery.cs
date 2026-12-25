using Mediator;
using PrivateAI.Chat.Domain;

namespace PrivateAI.Chat.Application.GetConversation;

/// <summary>What was said in this conversation? <c>null</c> when it does not exist.</summary>
public sealed record GetConversationQuery(Guid ConversationId) : IQuery<ConversationDetails?>;

/// <summary>A conversation as it is shown, with its messages in order.</summary>
public sealed record ConversationDetails(
    Guid Id, string Title, DateTimeOffset CreatedAt, DateTimeOffset UpdatedAt, IReadOnlyList<MessageDetails> Messages);

/// <summary>A message, and the name to show for where its answer came from.</summary>
/// <param name="AnswerSourceLabel">
/// The connector's label, such as "Gudang" (its id when it is no longer registered); <c>null</c> for the built-in
/// sources, which the UI names itself, and for user messages.
/// </param>
public sealed record MessageDetails(Message Message, string? AnswerSourceLabel);
