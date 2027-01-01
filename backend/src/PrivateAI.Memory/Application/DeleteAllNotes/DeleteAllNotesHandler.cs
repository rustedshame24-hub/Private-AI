using Mediator;

namespace PrivateAI.Memory.Application.DeleteAllNotes;

/// <summary>Use case "the user wants every note to be forgotten", for good.</summary>
public sealed class DeleteAllNotesHandler(INoteRepository notes, IProposalRepository proposals) : ICommandHandler<DeleteAllNotesCommand, int>
{
    public async ValueTask<int> Handle(DeleteAllNotesCommand command, CancellationToken cancellationToken)
    {
        await proposals.DeleteAllAsync(cancellationToken);
        return await notes.DeleteAllAsync(cancellationToken);
    }
}
