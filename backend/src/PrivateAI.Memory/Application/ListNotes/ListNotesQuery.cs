using Mediator;

namespace PrivateAI.Memory.Application.ListNotes;

/// <summary>What is remembered of the user?</summary>
public sealed record ListNotesQuery : IQuery<RememberedNotes>;

/// <param name="IsOn">Whether any of it is used.</param>
/// <param name="Notes">The one that changed last first.</param>
public sealed record RememberedNotes(bool IsOn, IReadOnlyList<ListedNote> Notes);

/// <param name="ConversationTitle">What the conversation it was said in is called; <c>null</c> when it was written by itself.</param>
/// <param name="IsOver">Whether its last day has passed, so that it is no longer used.</param>
public sealed record ListedNote(SavedNote Note, string? ConversationTitle, bool IsOver);
