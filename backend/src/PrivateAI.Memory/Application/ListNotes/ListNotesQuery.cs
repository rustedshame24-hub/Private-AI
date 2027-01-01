using Mediator;
using PrivateAI.Memory.Application.ProposeNote;

namespace PrivateAI.Memory.Application.ListNotes;

/// <summary>What is remembered of the user?</summary>
public sealed record ListNotesQuery : IQuery<RememberedNotes>;

/// <param name="IsOn">Whether any of it is used.</param>
/// <param name="Notes">The one that changed last first.</param>
public sealed record RememberedNotes(bool IsOn, IReadOnlyList<ListedNote> Notes, ProposalsSoFar Proposals);

/// <summary>What was proposed to the user, which shows how good the proposals are.</summary>
/// <param name="Open">What they have not decided on; empty while remembering is turned off.</param>
/// <param name="Saved">How many they made a note of.</param>
/// <param name="Ignored">How many they did not want.</param>
public sealed record ProposalsSoFar(IReadOnlyList<OpenProposal> Open, int Saved, int Ignored);

/// <param name="ConversationTitle">What the conversation it was said in is called; <c>null</c> when it was written by itself.</param>
/// <param name="IsOver">Whether its last day has passed, so that it is no longer used.</param>
public sealed record ListedNote(SavedNote Note, string? ConversationTitle, bool IsOver);
