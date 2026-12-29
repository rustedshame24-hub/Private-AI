namespace PrivateAI.SharedKernel.Tools;

/// <summary>
/// A toolbox's part of the instructions that turn a follow-up such as "bikin pie" into a question that stands on its own.
/// The chat adds what is the same for every toolbox. Together they are a text whose accuracy was measured, so a change
/// needs the quality tests that ask follow-ups, before and after.
/// </summary>
/// <param name="About">What the chat is about, as in "a chat about stock in the warehouse".</param>
/// <param name="Topic">The same in a word or two, as in "if it is not about stock".</param>
public sealed record FollowUpGuide(string About, string Topic)
{
    /// <summary>
    /// What to add from the earlier messages and what to keep, one rule each; empty for the rules that fit any data.
    /// </summary>
    public IReadOnlyList<string> Rules { get; init; } = [];

    /// <summary>
    /// An earlier message, a last message and its rewrite, one example each; empty for examples about no data in
    /// particular. Their values must not be in the data: a small model copies examples, and a copied value then shows.
    /// </summary>
    public IReadOnlyList<string> Examples { get; init; } = [];
}

/// <summary>A follow-up and what the model made of it, for the toolbox to hold against each other.</summary>
/// <param name="Message">The user's last message.</param>
/// <param name="Rewritten">The question the model wrote from it and the earlier one.</param>
/// <param name="Earlier">The earlier question the model was given, complete with everything it took from the ones before it.</param>
/// <param name="Today">The user's date, for periods such as "bulan lalu".</param>
public sealed record FollowUpRewrite(string Message, string Rewritten, string Earlier, DateOnly Today);

/// <summary>What kind of mistake a rewrite has.</summary>
public enum RewriteProblemKind
{
    /// <summary>It is the message unchanged, though that only continues the earlier one.</summary>
    Unfinished,

    /// <summary>A number, name, month, chart or value of the message is not in it.</summary>
    LostWords,

    /// <summary>It does not keep the period of the message.</summary>
    LostPeriod,

    /// <summary>It has another period than the earlier question, though the message names none.</summary>
    ChangedPeriod,

    /// <summary>It has a period nobody named.</summary>
    AddedPeriod,

    /// <summary>It has a code nobody wrote, or narrows a question that is about everything with something of an earlier one.</summary>
    AddedCondition,

    /// <summary>It does not have something of the earlier question that still holds: a condition, the chart, or what was counted by.</summary>
    LostCondition,

    /// <summary>
    /// It still asks for the earlier answer's form, a chart or a count per group, though the message asks who, which or for a list.
    /// </summary>
    CarriedForm,
}

/// <summary>What is wrong with a rewrite.</summary>
/// <param name="Kind">For the log, which must not have the words of a question.</param>
/// <param name="Clause">What the model is told when it is asked once more, such as <c>it lost "pie" of the last message</c>.</param>
public sealed record RewriteProblem(RewriteProblemKind Kind, string Clause);
