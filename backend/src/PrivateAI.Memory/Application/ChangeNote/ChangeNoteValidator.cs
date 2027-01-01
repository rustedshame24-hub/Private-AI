using PrivateAI.SharedKernel.Messaging;

namespace PrivateAI.Memory.Application.ChangeNote;

public sealed class ChangeNoteValidator : IInputValidator<ChangeNoteCommand>
{
    public InvalidInput? Validate(ChangeNoteCommand message)
    {
        ArgumentNullException.ThrowIfNull(message);

        return NoteInput.Problem(message.Text, message.Kind, mayLeaveOutKind: false);
    }
}
