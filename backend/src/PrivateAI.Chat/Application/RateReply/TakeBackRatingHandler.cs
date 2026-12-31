using Mediator;

namespace PrivateAI.Chat.Application.RateReply;

/// <summary>Use case "the user takes their rating of a reply back".</summary>
public sealed class TakeBackRatingHandler(IConversationRepository conversations, IChatUnitOfWork unitOfWork)
    : ICommandHandler<TakeBackRatingCommand, bool>
{
    public async ValueTask<bool> Handle(TakeBackRatingCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);

        var conversation = await conversations.GetAsync(command.ConversationId, cancellationToken);
        if (conversation is null || conversation.Messages.All(message => message.Id != command.MessageId))
        {
            return false;
        }

        conversation.TakeBackRating(command.MessageId);
        await unitOfWork.SaveChangesAsync(cancellationToken);
        return true;
    }
}
