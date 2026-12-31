using Mediator;
using PrivateAI.Chat.Domain;
using PrivateAI.SharedKernel.Messaging;

namespace PrivateAI.Chat.Application.RateReply;

/// <summary>Use case "the user says whether a reply is right". Only the owner of a conversation can load it, so only they can rate in it.</summary>
public sealed class RateReplyHandler(IConversationRepository conversations, IChatUnitOfWork unitOfWork, TimeProvider clock)
    : ICommandHandler<RateReplyCommand, Validated<RateReplyOutcome>>
{
    public async ValueTask<Validated<RateReplyOutcome>> Handle(RateReplyCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);

        var conversation = await conversations.GetAsync(command.ConversationId, cancellationToken);
        if (conversation?.Messages.FirstOrDefault(message => message.Id == command.MessageId) is not { } reply)
        {
            return Validated.Accept<RateReplyOutcome>(new ReplyNotFound());
        }

        if (!reply.CanBeRated)
        {
            return Validated.Accept<RateReplyOutcome>(new NotAnAnswer());
        }

        // The validator has read both words already.
        _ = EnumCode.TryRead<RatingVerdict>(command.Verdict, out var verdict);
        RatingReason? reason = EnumCode.TryRead<RatingReason>(command.Reason, out var known) ? known : null;
        conversation.RateReply(reply.Id, verdict, reason, command.Correction, clock.GetUtcNow());
        await unitOfWork.SaveChangesAsync(cancellationToken);
        return Validated.Accept<RateReplyOutcome>(new ReplyRated(reply.Rating!));
    }
}
