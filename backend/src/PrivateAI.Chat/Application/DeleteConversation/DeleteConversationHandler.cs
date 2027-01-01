using Mediator;
using PrivateAI.Chat.Application.Summaries;
using PrivateAI.SharedKernel.Identity;

namespace PrivateAI.Chat.Application.DeleteConversation;

/// <summary>
/// Use case "the user deletes a conversation". It is gone at once; what finds conversations by what they are about is told in the
/// background, as it only has the id.
/// </summary>
public sealed class DeleteConversationHandler(
    IConversationRepository repository, ISummaryScheduler summaries, ICurrentUser user, TimeProvider timeProvider)
    : ICommandHandler<DeleteConversationCommand, bool>
{
    public async ValueTask<bool> Handle(DeleteConversationCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);

        var isDeleted = await repository.DeleteAsync(command.ConversationId, cancellationToken);
        if (isDeleted)
        {
            summaries.Schedule(
                new UnsummarisedConversation(command.ConversationId, user.UserId, user.TenantId, timeProvider.GetUtcNow()), isSoon: true);
        }

        return isDeleted;
    }
}
