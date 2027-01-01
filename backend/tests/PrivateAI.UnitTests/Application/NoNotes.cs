using PrivateAI.SharedKernel.Chat;

namespace PrivateAI.UnitTests.Application;

/// <summary>A user who never asked for anything to be remembered.</summary>
internal sealed class NoNotes : IRememberedNotes
{
    public Task<NotesForReply?> FindAsync(string question, NoteReading reading, CancellationToken cancellationToken) => Task.FromResult<NotesForReply?>(null);
}
