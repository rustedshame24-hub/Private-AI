using Mediator;

namespace PrivateAI.Chat.Contracts;

/// <summary>
/// What does the chat answer to this question? It goes the way a user's message goes: the same picker, instructions, tools and
/// default model. Nothing of it is saved, and no conversation is made.
/// </summary>
/// <param name="Question">What the user would type; not blank.</param>
/// <param name="Before">The question asked right before it in the same conversation, for one that goes on from it; <c>null</c> when it is the first.</param>
public sealed record AskQuestionQuery(string Question, string? Before = null) : IQuery<AnswerGiven>;

/// <param name="Ending">How it ended.</param>
/// <param name="Text">What the user would read; <c>null</c> when there is no answer.</param>
/// <param name="Source">The id of the answer source; <c>null</c> when it ended before one was chosen.</param>
/// <param name="Failure">Why there is no answer, as a code such as "Unavailable"; <c>null</c> when there is one.</param>
public sealed record AnswerGiven(AnswerEnding Ending, string? Text, string? Source, string? Failure = null)
{
    /// <summary>
    /// The rows of the tables the user would see with it, a line each; <c>null</c> without one. They are a system's data, so they are
    /// only to look something up in and not to save.
    /// </summary>
    public string? Rows { get; init; }
}

public enum AnswerEnding
{
    /// <summary>The model wrote an answer.</summary>
    Answered,

    /// <summary>The user was told that no document has it.</summary>
    NotFound,

    /// <summary>The user was asked which question was meant.</summary>
    AskedBack,

    /// <summary>Something that can be expected to fail did, such as a model server that is down.</summary>
    Failed,
}
