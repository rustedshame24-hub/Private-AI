using Mediator;
using PrivateAI.Memory.Application.RecallNotes;
using PrivateAI.SharedKernel.Chat;

namespace PrivateAI.Memory.Application;

/// <summary>Writes the notes that matter for a question as the model reads them.</summary>
public sealed class NotesForReplies(ISender sender, TimeProvider clock) : IRememberedNotes
{
    public async Task<NotesForReply?> FindAsync(string question, NoteReading reading, CancellationToken cancellationToken)
    {
        var (notes, failure) = await sender.Send(new RecallNotesCommand(question), cancellationToken);
        if (notes.Count == 0)
        {
            return failure is null ? null : new NotesForReply([], "", "", failure);
        }

        var lines = notes.Select(note => MemoryPrompts.Notes.Write("note", ("date", ConversationExcerpts.Day(note.ChangedAt, clock)), ("text", note.Text)));
        return new NotesForReply(
            [.. notes.Select(note => note.Id)],
            MemoryPrompts.Notes.Write(
                "in the answer", ("passages", reading == NoteReading.NextToPassages ? $"\n{MemoryPrompts.Notes["next to passages"]}" : ""), ("notes", string.Join('\n', lines))),
            string.Join('\n', notes.Select(note => note.Text)),
            failure);
    }
}
