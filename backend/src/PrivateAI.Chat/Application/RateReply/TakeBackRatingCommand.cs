using Mediator;

namespace PrivateAI.Chat.Application.RateReply;

/// <summary>The user takes their rating of a reply back. Answers <c>false</c> when there is no such message; one without a rating is fine.</summary>
public sealed record TakeBackRatingCommand(Guid ConversationId, Guid MessageId) : ICommand<bool>;
