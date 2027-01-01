using Mediator;

namespace PrivateAI.Memory.Application.DeleteNote;

/// <summary>Use case "the user wants a note to be forgotten", for good.</summary>
public sealed class DeleteNoteHandler(INoteRepository notes) : ICommandHandler<DeleteNoteCommand, bool>
{
    public async ValueTask<bool> Handle(DeleteNoteCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);

        return await notes.DeleteAsync(command.Id, cancellationToken);
    }
}
