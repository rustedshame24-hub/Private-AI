using Mediator;

namespace PrivateAI.Chat.Application.DeleteConversation;

/// <summary>Use case "the user deletes a conversation".</summary>
public sealed class DeleteConversationHandler(IConversationRepository repository) : ICommandHandler<DeleteConversationCommand, bool>
{
    public async ValueTask<bool> Handle(DeleteConversationCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);

        return await repository.DeleteAsync(command.ConversationId, cancellationToken);
    }
}
