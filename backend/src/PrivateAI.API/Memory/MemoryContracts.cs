using PrivateAI.API.Description;
using PrivateAI.Memory.Application;
using PrivateAI.Memory.Application.ListNotes;
using PrivateAI.Memory.Application.ProposeNote;
using PrivateAI.Memory.Application.SaveNote;
using PrivateAI.Memory.Domain;
using PrivateAI.SharedKernel.Messaging;

namespace PrivateAI.API.Memory;

/// <summary>Body of GET /api/memories.</summary>
/// <param name="IsOn">Whether notes and earlier conversations are used.</param>
/// <param name="Notes">The one that changed last first.</param>
/// <param name="Proposals">What was proposed to the user so far.</param>
internal sealed record MemoriesResponse(bool IsOn, IReadOnlyList<MemoryNoteResponse> Notes, MemoryProposalsResponse Proposals)
{
    public static MemoriesResponse From(RememberedNotes memory) =>
        new(memory.IsOn, [.. memory.Notes.Select(MemoryNoteResponse.From)], MemoryProposalsResponse.From(memory.Proposals));
}

/// <param name="Open">Those the user has not decided on; empty while remembering is off.</param>
/// <param name="Saved">How many the user made a note of.</param>
/// <param name="Ignored">How many the user did not want.</param>
internal sealed record MemoryProposalsResponse(IReadOnlyList<MemoryProposalResponse> Open, int Saved, int Ignored)
{
    public static MemoryProposalsResponse From(ProposalsSoFar proposals) =>
        new([.. proposals.Open.Select(MemoryProposalResponse.From)], proposals.Saved, proposals.Ignored);
}

/// <summary>Something the user said that may be worth remembering. It is not remembered until they save it.</summary>
/// <param name="ReplyId">The reply to show it under.</param>
/// <param name="Text">What they said, in their own words.</param>
/// <param name="Kind">The kind of note it would be: preference, context or decision.</param>
internal sealed record MemoryProposalResponse(Guid Id, Guid ConversationId, Guid ReplyId, string Text, [WordsOf<NoteKind>] string Kind)
{
    public static MemoryProposalResponse From(OpenProposal proposal) =>
        new(proposal.Id, proposal.ConversationId, proposal.ReplyId, proposal.Text, EnumCode.Of(proposal.Kind));
}

/// <summary>Body of POST /api/memories/proposals: a reply that was just finished.</summary>
internal sealed record ProposeMemoryRequest(Guid ConversationId, Guid ReplyId);

/// <summary>One thing the user wants to be remembered.</summary>
/// <param name="Kind">preference (read for every question), context or decision (read when it matters for the question).</param>
/// <param name="ValidUntil">The last day it holds; null when it holds until it is deleted.</param>
/// <param name="ConversationId">Where it was said, which deletes the note when it is deleted; null when it was written by itself.</param>
/// <param name="ConversationTitle">What that conversation is called; null in the answer to a change.</param>
/// <param name="IsOver">Whether its last day has passed, so that it is no longer used.</param>
internal sealed record MemoryNoteResponse(
    Guid Id,
    string Text,
    [WordsOf<NoteKind>] string Kind,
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
/// <param name="ProposalId">The proposal this answers, also when the user changed its words; the conversation of that is then used.</param>
internal sealed record SaveMemoryRequest(
    string? Text, [WordsOf<NoteKind>] string? Kind = null, DateOnly? ValidUntil = null, Guid? ConversationId = null, Guid? ProposalId = null);

/// <param name="Note">The note, or the one that said the same already.</param>
/// <param name="MayReplace">An earlier note about nearly the same, to ask the user whether it should go; null when there is none.</param>
internal sealed record MemorySavedResponse(MemoryNoteResponse Note, MemoryNoteResponse? MayReplace)
{
    public static MemorySavedResponse From(NoteSaved saved) =>
        new(MemoryNoteResponse.From(saved.Note), saved.MayReplace is null ? null : MemoryNoteResponse.From(saved.MayReplace));
}

/// <summary>Body of PUT /api/memories/{id}: the whole note.</summary>
internal sealed record ChangeMemoryRequest(string? Text, [WordsOf<NoteKind>] string? Kind, DateOnly? ValidUntil = null);

/// <summary>Body of PUT /api/memories/settings.</summary>
internal sealed record MemorySettingsRequest(bool IsOn);
