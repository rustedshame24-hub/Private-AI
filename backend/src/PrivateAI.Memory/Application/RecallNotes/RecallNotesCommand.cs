using Mediator;

namespace PrivateAI.Memory.Application.RecallNotes;

/// <summary>Which notes matter for a question? A command, as a note gets its vector when it is first looked for.</summary>
/// <param name="Question">What the user asks, with the question before it when it goes on from that.</param>
public sealed record RecallNotesCommand(string Question) : ICommand<RecalledNotes>;

/// <param name="Notes">The oldest first.</param>
/// <param name="Failure">Why only those that matter for every question are there; <c>null</c> when all could be looked at.</param>
public sealed record RecalledNotes(IReadOnlyList<SavedNote> Notes, Exception? Failure = null);
