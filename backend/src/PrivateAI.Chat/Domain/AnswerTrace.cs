using PrivateAI.SharedKernel.Chat;
using PrivateAI.SharedKernel.Tools;

namespace PrivateAI.Chat.Domain;

/// <summary>
/// How one question was answered, or why it was not (ADR-0038). It belongs to the question and not to the reply, as a question that
/// failed has none.
/// </summary>
/// <remarks>
/// It has no data a connected system returned: that may be personal, and the reply already says what mattered. A refused rewrite
/// may repeat what the user wrote, so a trace is as private as its conversation and deleted with it.
/// </remarks>
public sealed class AnswerTrace
{
    public Guid QuestionId { get; private set; }

    /// <summary>What the user got; <c>null</c> when nothing was saved.</summary>
    public Guid? ReplyId { get; private set; }

    /// <summary>The id everything done for the question was logged with; <c>null</c> when it has none.</summary>
    public string? TraceId { get; init; }

    public required DateTimeOffset StartedAt { get; init; }

    /// <summary>How long it took until the reply was complete, or until it ended without one.</summary>
    public required TimeSpan Duration { get; init; }

    public required AnswerOutcome Outcome { get; init; }

    /// <summary>Why there is no answer, as a code; <c>null</c> when there is one.</summary>
    public string? Failure { get; init; }

    /// <summary>What code recognised as wrong; it cannot tell whether an answer is right.</summary>
    public IReadOnlyList<AnswerProblem> Problems { get; init; } = [];

    /// <summary>How the message was read; <c>null</c> when it ended before that.</summary>
    public MessageKind? Kind { get; init; }

    /// <summary>Where the answer came from; <c>null</c> when it ended before that was chosen.</summary>
    public SourceId? Source { get; init; }

    public AnswerSourceChosenBy? ChosenBy { get; init; }

    /// <summary>Why a source could not look at the question before the picker, which then chose without it; <c>null</c> when all could.</summary>
    public string? HintFailure { get; init; }

    public required string Model { get; init; }

    /// <summary>How freely the model wrote; <c>null</c> for the model's own setting.</summary>
    public double? Temperature { get; init; }

    /// <summary>
    /// How many of the first messages the model saw a summary of, as not all of them fitted; <c>null</c> when it saw none.
    /// </summary>
    public int? SummarisedMessages { get; init; }

    public required AnswerVersions Versions { get; init; }

    /// <summary>What was done, in order. One that failed is the last, without tokens.</summary>
    public IReadOnlyList<AnswerStep> Steps { get; init; } = [];

    /// <summary>What the model made of a follow-up that could not be used.</summary>
    public IReadOnlyList<RefusedRewrite> RefusedRewrites { get; init; } = [];

    internal void BelongsTo(Message question, Message? reply)
    {
        QuestionId = question.Id;
        ReplyId = reply?.Id;
    }
}

/// <summary>How answering a question ended.</summary>
public enum AnswerOutcome
{
    /// <summary>The model wrote an answer.</summary>
    Answered,

    /// <summary>No document answers it, and the application said so.</summary>
    NotFound,

    /// <summary>The user was asked which question was meant.</summary>
    AskedBack,

    /// <summary>Something did not work, so there is no answer.</summary>
    Failed,

    /// <summary>The user did not wait for it.</summary>
    Stopped,
}

/// <summary>What code can recognise as wrong with an answer, to be looked at by a person.</summary>
public enum AnswerProblem
{
    /// <summary>No document answers the question, or one of its codes is in none.</summary>
    NotFound,

    /// <summary>A tool the model called did not work.</summary>
    ToolFailed,

    /// <summary>The answer has a number or a citation that is not in its passages (<see cref="MessageCheck"/>).</summary>
    NeedsCheck,

    /// <summary>There is no answer.</summary>
    NoAnswer,
}

public enum AnswerStepKind
{
    /// <summary>The sources looked at the question before one was chosen, such as a search of the documents.</summary>
    Search,

    /// <summary>The model chose the source.</summary>
    PickSource,

    /// <summary>The chosen source got ready: passages, or the tools of a system.</summary>
    Prepare,

    /// <summary>The model completed a follow-up.</summary>
    Rewrite,

    /// <summary>The model could call the tools; without a call it answered at once, and this is an <see cref="Answer"/>.</summary>
    ChooseTool,

    RunTool,

    Answer,
}

/// <param name="Duration">By the clock, so it includes waiting for the model to load.</param>
public sealed record AnswerStep(AnswerStepKind Kind, TimeSpan Duration, int PromptTokens = 0, int CompletionTokens = 0);

public sealed record RefusedRewrite(string Text, IReadOnlyList<RewriteProblemKind> Problems);

/// <summary>What an answer was made with, apart from the model: two that differ may answer the same question differently.</summary>
/// <param name="Prompts">Of the prompts that come with the application.</param>
/// <param name="Configuration">The version the customer's folder gives itself.</param>
/// <param name="Fingerprint">Of what is in that folder.</param>
/// <param name="Build">The commit the application was built from.</param>
public sealed record AnswerVersions(string Prompts, string Configuration, string Fingerprint, string Build);
