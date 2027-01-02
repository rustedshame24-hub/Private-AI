using PrivateAI.SharedKernel.Charts;
using PrivateAI.SharedKernel.Tables;

namespace PrivateAI.SharedKernel.Tools;

/// <summary>
/// A function the model may ask the application to run while it writes a reply ("tool calling").
/// The model never runs anything itself: it names a tool and its arguments, the application runs it and
/// sends the result back, and the model answers from that result.
/// </summary>
/// <param name="Name">Name the model uses to call it, for example "data_pesanan".</param>
/// <param name="Description">When to use the tool, written for the model.</param>
/// <param name="Parameters">Its arguments; all are text.</param>
public sealed record ChatTool(string Name, string Description, IReadOnlyList<ChatToolParameter> Parameters);

/// <summary>One argument of a <see cref="ChatTool"/>. Arguments are always text, so "0098383" keeps its zeros.</summary>
public sealed record ChatToolParameter(string Name, string Description, bool Required);

/// <summary>The model asks for a tool to be run with these arguments (all as text).</summary>
public sealed record ChatToolCall(string Name, IReadOnlyDictionary<string, string> Arguments);

/// <summary>The question a tool call is for.</summary>
/// <param name="Text">As the model got it: a follow-up already rewritten into a question that stands on its own.</param>
/// <param name="Today">The user's date, the same one the model was told.</param>
public sealed record AskedQuestion(string Text, DateOnly Today);

/// <summary>What running a tool produced: text for the model, and possibly a chart for the user.</summary>
/// <param name="Content">Given to the model in the answer round, which answers from it.</param>
/// <param name="Succeeded">False when the arguments were wrong or the data source failed; the content says why.</param>
/// <param name="RecordCount">How many records the tool found, for the user to see.</param>
/// <param name="Chart">
/// Counts the code drew from the data for the user (the model only describes them); <c>null</c> when the tool
/// draws no chart or had nothing to draw.
/// </param>
public sealed record ChatToolResult(string Content, bool Succeeded, int RecordCount, MessageChart? Chart = null)
{
    /// <summary>What the tool was really run with; <c>null</c> when that is what the model wrote.</summary>
    public IReadOnlyDictionary<string, string>? Arguments { get; init; }

    /// <summary>The number the result comes down to, for the user to see; <c>null</c> when it is not exactly one.</summary>
    public KeyNumber? KeyNumber { get; init; }

    /// <summary>
    /// Every row it found, or a row per group it counted; <c>null</c> when there is nothing to show in a table. Whether the user is shown
    /// it is for the chat to say.
    /// </summary>
    public DataTable? Table { get; init; }

    /// <summary>The arguments the model filled in without the question asking for it, by name; the tool ran without them.</summary>
    public IReadOnlyList<string> LeftOut { get; init; } = [];

    /// <summary>How the tool came to this, for the log; neither the model nor the user is told.</summary>
    public ToolRunDetails Details { get; init; } = ToolRunDetails.None;
}

/// <summary>
/// A set of tools offered to the model together, and the code that runs them. A reply takes two rounds: in the
/// first the model may call tools (<see cref="Instructions"/>); in the second it gets no tools and answers from
/// the results, which are part of its instructions (<see cref="AnswerInstructions"/>).
/// </summary>
/// <remarks>
/// Results are not sent back as "tool" messages: measured with llama3.1:8b, it then answered correctly only about
/// half the time (it asked follow-up questions or said nothing was found), against 30 of 30 with the results in
/// its instructions, the way document passages are given for useKnowledge.
/// </remarks>
public interface IChatToolbox
{
    IReadOnlyList<ChatTool> Tools { get; }

    /// <summary>The same tools with what the model is not told: what they do to the data, and their version.</summary>
    IReadOnlyList<CatalogTool> Catalog { get; }

    /// <summary>
    /// Tokens to keep free in the context window for the tools' definitions and their results, so they never
    /// push the system prompt out of a small model's window.
    /// </summary>
    int ReservedTokens { get; }

    /// <summary>
    /// How and when to call the tools, added to the system prompt of the first round. Relative dates are worked
    /// out from <paramref name="today"/>.
    /// </summary>
    string Instructions(DateOnly today);

    /// <summary>
    /// The results of the first round as data to answer from, with how to answer, added to the system prompt of
    /// the second round (which offers no tools).
    /// </summary>
    string AnswerInstructions(DateOnly today, IReadOnlyList<ChatToolResult> results);

    /// <summary>
    /// The call that answers a message which only asks what can be asked, such as "ada pilihan chart apa aja?"; the
    /// chat then runs it without asking the model to rewrite the message or to choose a tool. <c>null</c> for any other
    /// message, and always for tools without help.
    /// </summary>
    ChatToolCall? HelpCall(string message);

    /// <summary>What a follow-up in a chat with these tools is rewritten with, before the first round.</summary>
    FollowUpGuide FollowUp { get; }

    /// <summary>
    /// What is wrong with a rewritten follow-up: something the user wrote that it lost, or something in it that nobody
    /// wrote. Only the toolbox knows which words mean something in its data. None when the rewrite can be used.
    /// </summary>
    IReadOnlyList<RewriteProblem> RewriteProblems(FollowUpRewrite rewrite);

    /// <summary>
    /// Runs one call. Wrong arguments and data source outages come back as an unsuccessful result the model
    /// can explain, never as an exception.
    /// </summary>
    /// <param name="question">For holding the arguments against what the user asked.</param>
    /// <exception cref="OperationCanceledException">The request was cancelled.</exception>
    Task<ChatToolResult> RunAsync(ChatToolCall toolCall, AskedQuestion question, CancellationToken cancellationToken);

    /// <summary>
    /// Runs a call of an earlier reply again, for its rows as they are now. Nothing of it is held against a question: the arguments are
    /// those the tool really ran with (<see cref="ChatToolResult.Arguments"/>).
    /// </summary>
    /// <param name="askedOn">The user's date when it was asked, which "this month" in the arguments is about.</param>
    /// <exception cref="OperationCanceledException">The request was cancelled.</exception>
    Task<ChatToolResult> RunAgainAsync(ChatToolCall toolCall, DateOnly askedOn, CancellationToken cancellationToken);
}
