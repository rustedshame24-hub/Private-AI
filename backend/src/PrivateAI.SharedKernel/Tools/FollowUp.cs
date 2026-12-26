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
/// <param name="Rewritten">The question the model wrote from it and the earlier ones.</param>
/// <param name="Earlier">The user's earlier questions the model was given, oldest first.</param>
/// <param name="Today">The user's date, for periods such as "bulan lalu".</param>
public sealed record FollowUpRewrite(string Message, string Rewritten, IReadOnlyList<string> Earlier, DateOnly Today);
