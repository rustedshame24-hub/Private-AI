using Mediator;
using PrivateAI.Memory.Application.RecallNotes;
using PrivateAI.Memory.Domain;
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
            return failure is null ? null : new NotesForReply([], "", "", "", failure);
        }

        var how = notes.Where(note => note.Kind == NoteKind.Preference).Select(note => note.Text).ToList();
        var lines = notes.Where(note => note.Kind != NoteKind.Preference).Select(note => MemoryPrompts.Notes.Write("note", ("date", ConversationExcerpts.Day(note.ChangedAt, clock)), ("text", note.Text))).ToList();
        return new NotesForReply(
            [.. notes.Select(note => note.Id)],
            lines.Count == 0 ? "" : MemoryPrompts.Notes.Write(
                "about the user",
                ("otherwise", MemoryPrompts.Notes[reading == NoteReading.NextToPassages ? "otherwise, next to passages" : "otherwise, by itself"]),
                ("notes", string.Join('\n', lines))),
            how.Count == 0 ? "" : MemoryPrompts.Notes.Write("how to answer", ("notes", string.Join("; ", how))),
            string.Join('\n', notes.Select(note => note.Text)),
            failure);
    }
}
