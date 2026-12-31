using Mediator;
using PrivateAI.Chat.Domain;
using PrivateAI.SharedKernel.Messaging;

namespace PrivateAI.Chat.Application.RateReply;

/// <summary>The user says whether a reply is right, or changes what they said.</summary>
/// <param name="ConversationId">The conversation the reply is in.</param>
/// <param name="MessageId">The reply.</param>
/// <param name="Verdict">A <see cref="RatingVerdict"/> as the API writes it: "right" or "wrong".</param>
/// <param name="Reason">A <see cref="RatingReason"/> as the API writes it, such as "wrongSource"; only for a wrong reply.</param>
/// <param name="Correction">What the answer should have been; only for a wrong reply.</param>
public sealed record RateReplyCommand(Guid ConversationId, Guid MessageId, string? Verdict, string? Reason, string? Correction)
    : ICommand<Validated<RateReplyOutcome>>;

/// <summary>Result of <see cref="RateReplyCommand"/>.</summary>
public abstract record RateReplyOutcome;

public sealed record ReplyRated(MessageRating Rating) : RateReplyOutcome;

/// <summary>The conversation does not exist (anymore), or has no such message.</summary>
public sealed record ReplyNotFound : RateReplyOutcome;

/// <summary>The message is a question: the user's own, or one back to them.</summary>
public sealed record NotAnAnswer : RateReplyOutcome;
