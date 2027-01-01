using PrivateAI.Memory.Application;
using PrivateAI.Memory.Application.ListNotes;
using PrivateAI.Memory.Application.SaveNote;
using PrivateAI.SharedKernel.Messaging;

namespace PrivateAI.API.Memory;

/// <summary>Body of GET /api/memories.</summary>
/// <param name="IsOn">Whether notes and earlier conversations are used.</param>
/// <param name="Notes">The one that changed last first.</param>
internal sealed record MemoriesResponse(bool IsOn, IReadOnlyList<MemoryNoteResponse> Notes)
{
    public static MemoriesResponse From(RememberedNotes memory) => new(memory.IsOn, [.. memory.Notes.Select(MemoryNoteResponse.From)]);
}

/// <summary>One thing the user wants to be remembered.</summary>
/// <param name="Kind">preference (read for every question), context or decision (read when it matters for the question).</param>
/// <param name="ValidUntil">The last day it holds; null when it holds until it is deleted.</param>
/// <param name="ConversationId">Where it was said, which deletes the note when it is deleted; null when it was written by itself.</param>
/// <param name="ConversationTitle">What that conversation is called; null in the answer to a change.</param>
/// <param name="IsOver">Whether its last day has passed, so that it is no longer used.</param>
internal sealed record MemoryNoteResponse(
    Guid Id,
    string Text,
    string Kind,
    DateOnly? ValidUntil,
    Guid? ConversationId,
    string? ConversationTitle,
    bool IsOver,
    DateTimeOffset CreatedAt,
    DateTimeOffset ChangedAt)
{
    public static MemoryNoteResponse From(ListedNote listed) => From(listed.Note, listed.ConversationTitle, listed.IsOver);

    public static MemoryNoteResponse From(SavedNote note, string? conversationTitle = null, bool isOver = false) =>
        new(note.Id, note.Text, EnumCode.Of(note.Kind), note.ValidUntil, note.ConversationId, conversationTitle, isOver, note.CreatedAt, note.ChangedAt);
}

/// <summary>Body of POST /api/memories.</summary>
/// <param name="Text">What to remember, at most 300 characters. A password, a token or a key is refused.</param>
/// <param name="Kind">preference, context or decision; leave it out to go by the words.</param>
/// <param name="ValidUntil">The last day it holds.</param>
/// <param name="ConversationId">Where it was said.</param>
internal sealed record SaveMemoryRequest(string? Text, string? Kind = null, DateOnly? ValidUntil = null, Guid? ConversationId = null);

/// <param name="Note">The note, or the one that said the same already.</param>
/// <param name="MayReplace">An earlier note about nearly the same, to ask the user whether it should go; null when there is none.</param>
internal sealed record MemorySavedResponse(MemoryNoteResponse Note, MemoryNoteResponse? MayReplace)
{
    public static MemorySavedResponse From(NoteSaved saved) =>
        new(MemoryNoteResponse.From(saved.Note), saved.MayReplace is null ? null : MemoryNoteResponse.From(saved.MayReplace));
}

/// <summary>Body of PUT /api/memories/{id}: the whole note.</summary>
internal sealed record ChangeMemoryRequest(string? Text, string? Kind, DateOnly? ValidUntil = null);

/// <summary>Body of PUT /api/memories/settings.</summary>
internal sealed record MemorySettingsRequest(bool IsOn);
