using PrivateAI.SharedKernel.Messaging;

namespace PrivateAI.Memory.Application.SaveNote;

public sealed class SaveNoteValidator : IInputValidator<SaveNoteCommand>
{
    public InvalidInput? Validate(SaveNoteCommand message)
    {
        ArgumentNullException.ThrowIfNull(message);

        return NoteInput.Problem(message.Text, message.Kind, mayLeaveOutKind: true);
    }
}
