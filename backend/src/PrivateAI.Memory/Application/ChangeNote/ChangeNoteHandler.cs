using Mediator;
using PrivateAI.Memory.Domain;
using PrivateAI.SharedKernel.Messaging;

namespace PrivateAI.Memory.Application.ChangeNote;

/// <summary>Use case "the user changes a note". Its vector is made again when it is next looked for.</summary>
public sealed class ChangeNoteHandler(INoteRepository notes, IMemoryUnitOfWork unitOfWork, TimeProvider clock)
    : ICommandHandler<ChangeNoteCommand, Validated<SavedNote?>>
{
    public async ValueTask<Validated<SavedNote?>> Handle(ChangeNoteCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);

        if (await notes.GetAsync(command.Id, cancellationToken) is not { } note)
        {
            return Validated.Accept<SavedNote?>(null);
        }

        _ = EnumCode.TryRead<NoteKind>(command.Kind, out var kind); // the validator has read it already
        note.Change(command.Text!, kind, command.ValidUntil, clock.GetUtcNow());
        await unitOfWork.SaveChangesAsync(cancellationToken);
        return Validated.Accept<SavedNote?>(SavedNote.Of(note));
    }
}
