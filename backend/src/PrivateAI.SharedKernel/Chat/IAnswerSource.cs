using PrivateAI.SharedKernel.Tools;

namespace PrivateAI.SharedKernel.Chat;

/// <summary>
/// One place an answer can come from. It brings along everything the chat needs to offer it, choose it and answer from
/// it, so a new source is added by registering one of these and nothing else changes (ADR-0025).
/// </summary>
public interface IAnswerSource
{
    AnswerSourceInfo Info { get; }

    /// <summary>How the answer source picker is told about it.</summary>
    PickerGuide Guide { get; }

    /// <summary>What plain chat says it can be asked; <c>null</c> to say nothing.</summary>
    SourceCapability? Capability => null;

    /// <summary>
    /// Tells a follow-up of a question to this source from a new one; <c>null</c> for a source that gets the conversation as it
    /// is, such as plain chat.
    /// </summary>
    IQuestionReader? Questions => null;

    /// <summary>
    /// How a message goes on from the question this source answered right before it, for a source that searches for the two
    /// together as they were typed. Always <see cref="QuestionRelation.New"/> for one that does not, or that has
    /// <see cref="Questions"/>.
    /// </summary>
    /// <returns>
    /// <see cref="QuestionRelation.FollowUp"/>: the source keeps the message. <see cref="QuestionRelation.Unclear"/>: the picker
    /// chooses, and if it chooses this source again, the two are searched together.
    /// </returns>
    QuestionRelation RelateToLast(string message) => QuestionRelation.New;

    /// <summary>How what was looked up in it is shown; <c>null</c> for a source that looks nothing up.</summary>
    ILookupView? Lookups => null;

    /// <summary>Whether the model reads what the user wants to be remembered (<see cref="IRememberedNotes"/>) with what this source gives it.</summary>
    NoteReading Notes => NoteReading.Never;

    /// <summary>
    /// Whether the picker may choose it now. A source that is not offered can still be named in a request, and then
    /// says itself what is missing.
    /// </summary>
    Task<bool> IsOfferedAsync(CancellationToken cancellationToken) => Task.FromResult(true);

    /// <summary>
    /// Whether the words of a message say that it is for this source. Only for a source that few messages can be about.
    /// </summary>
    /// <returns>
    /// <c>true</c>: they do, and nobody has to choose. <c>false</c>: it cannot be, and the picker is not told about the source, so its
    /// instructions, and how well it chooses, stay as they are for such a message. <c>null</c>: the words cannot tell, and the picker chooses.
    /// </returns>
    bool? IsMeantBy(string message) => null;

    /// <summary>
    /// What the source can tell the picker about this message, such as a passage that looks like it; <c>null</c> when
    /// it has nothing to say. Given back in <see cref="SourceQuestion.Hint"/> when the source is chosen.
    /// </summary>
    /// <param name="message">What the user wrote.</param>
    /// <param name="goesOnFrom">The question it clearly goes on from (<see cref="RelateToLast"/>); <c>null</c> when it does not.</param>
    /// <param name="cancellationToken">Cancels looking.</param>
    Task<SourceHint?> FindHintAsync(string message, string? goesOnFrom, CancellationToken cancellationToken) => Task.FromResult<SourceHint?>(null);

    /// <summary>What the model needs to answer the question from this source.</summary>
    Task<SourceAnswer> PrepareAsync(SourceQuestion question, CancellationToken cancellationToken);
}

/// <param name="Id">Its name in the API, in the database and in the configuration.</param>
/// <param name="Label">Shown to the user: "Dijawab dari: {Label}". The customer's configuration may give another name.</param>
/// <param name="About">What can be asked, for the user, in the start page's list; <c>null</c> to leave it out there.</param>
/// <param name="System">The system its data comes from, as shown to the user; <c>null</c> when it looks nothing up in one.</param>
public sealed record AnswerSourceInfo(SourceId Id, string Label, string? About = null, string? System = null);

/// <summary>One thing the user can ask about, for plain chat.</summary>
/// <param name="Order">Where the line goes; lowest first.</param>
/// <param name="Charts">What can be shown as a pie or bar chart, such as "orders"; <c>null</c> when nothing is.</param>
public sealed record SourceCapability(int Order, string Text, string? Charts = null);

/// <summary>What a source found for a message before the picker chose. A source may derive its own, to keep what it found.</summary>
/// <param name="PickerLine">Given to the picker with the message; <c>null</c> to say nothing.</param>
/// <param name="Failure">Why the source could not look; the picker then chooses without a hint, and the caller logs this.</param>
/// <param name="Missing">
/// A sentence for the user about what the message names and the source does not have: "M-15 tidak ditemukan ...". Said above
/// the reply when the picker chooses plain chat, as the model would talk around it; <c>null</c> when nothing is missing.
/// </param>
public record SourceHint(string? PickerLine, Exception? Failure = null, string? Missing = null);

/// <param name="Hint">What this source found for the message before it was chosen; <c>null</c> when it was not asked.</param>
/// <param name="Offered">Every source that can be asked now, this one included.</param>
/// <param name="GoesOnFrom">The question it may go on from (<see cref="IAnswerSource.RelateToLast"/>); <c>null</c> when it is one of its own.</param>
/// <param name="ConversationId">The conversation it is asked in.</param>
/// <param name="IsTried">Whether nothing of it is saved, so that the source may not save anything either.</param>
/// <param name="TokenBudget">Tokens for what the source adds to the system prompt, together with the question as it has it asked. The notes of the user are off it.</param>
public sealed record SourceQuestion(
    string Message, SourceHint? Hint, IReadOnlyList<IAnswerSource> Offered, string? GoesOnFrom, Guid ConversationId, int TokenBudget, bool IsTried = false);
