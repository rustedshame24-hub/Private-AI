namespace PrivateAI.SharedKernel.Chat;

/// <summary>Gives a reply what the user wants to be remembered. Filled by the Memory module; the chat knows nothing else of it.</summary>
public interface IRememberedNotes
{
    /// <param name="question">What the user asks, with the question before it when it goes on from that.</param>
    /// <param name="reading">How the source that answers lets them be read; not <see cref="NoteReading.Never"/>.</param>
    /// <param name="cancellationToken">Cancels looking.</param>
    /// <returns><c>null</c> when there is nothing to remember for this question.</returns>
    Task<NotesForReply?> FindAsync(string question, NoteReading reading, CancellationToken cancellationToken);
}

/// <summary>Whether the model reads what the user wants to be remembered with what an answer source gives it.</summary>
public enum NoteReading
{
    /// <summary>Not for a source of data: "aku di bagian Gudang" would filter data that nobody asked to filter.</summary>
    Never,

    WithTheQuestion,

    /// <summary>With passages, which are right when a note says otherwise.</summary>
    NextToPassages,
}

/// <param name="Ids">The notes, in the order the model reads them; empty when only <paramref name="Failure"/> is there to tell.</param>
/// <param name="Instructions">What to know about the user and how to use it, added to the system prompt; empty without such a note.</param>
/// <param name="AfterQuestion">
/// How the user wants to be answered, added to their question: a small model hardly follows it from the system prompt. Empty without such a note.
/// </param>
/// <param name="Said">What the notes say, without anything else: a number from it is not made up.</param>
/// <param name="Failure">Why those that matter for the question could not be looked up; the reply then goes without them, and the caller logs this.</param>
public sealed record NotesForReply(IReadOnlyList<Guid> Ids, string Instructions, string AfterQuestion, string Said, Exception? Failure = null);
