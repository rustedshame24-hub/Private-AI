using PrivateAI.Domain.Conversations;

namespace PrivateAI.Application.Chat;

/// <summary>
/// A function the model may ask the application to run while it writes a reply ("tool calling").
/// The model never runs anything itself: it names a tool and its arguments, the application runs it and
/// sends the result back, and the model answers from that result.
/// </summary>
/// <param name="Name">Name the model uses to call it, for example "cari_absensi".</param>
/// <param name="Description">When to use the tool, written for the model.</param>
/// <param name="Parameters">Its arguments; all are text.</param>
public sealed record ChatTool(string Name, string Description, IReadOnlyList<ChatToolParameter> Parameters);

/// <summary>One argument of a <see cref="ChatTool"/>. Arguments are always text, so "0098383" keeps its zeros.</summary>
public sealed record ChatToolParameter(string Name, string Description, bool Required);

/// <summary>The model asks for a tool to be run with these arguments (all as text).</summary>
public sealed record ChatToolCall(string Name, IReadOnlyDictionary<string, string> Arguments);

/// <summary>What running a tool produced: text for the model, and possibly a chart for the user.</summary>
/// <param name="Content">Given to the model in the answer round, which answers from it.</param>
/// <param name="Succeeded">False when the arguments were wrong or the data source failed; the content says why.</param>
/// <param name="RecordCount">How many records the tool found, for the user to see.</param>
/// <param name="Chart">
/// Counts the code drew from the data for the user (the model only describes them); <c>null</c> when the tool
/// draws no chart or had nothing to draw.
/// </param>
public sealed record ChatToolResult(string Content, bool Succeeded, int RecordCount, MessageChart? Chart = null);

/// <summary>The tools offered for one reply, and what the system prompts of its two rounds are built from.</summary>
/// <param name="BaseSystemPrompt">The configured system prompt, before any tool instructions.</param>
/// <param name="Today">The user's date, for relative dates such as "kemarin".</param>
internal sealed record ToolUse(IChatToolbox Toolbox, string BaseSystemPrompt, DateOnly Today)
{
    /// <summary>System prompt of the first round, in which the model may call the tools.</summary>
    public string ChoosingPrompt => $"{BaseSystemPrompt}\n\n{Toolbox.Instructions(Today)}";

    /// <summary>System prompt of the second round, in which the model answers from the results.</summary>
    public string AnsweringPrompt(IReadOnlyList<ChatToolResult> results) =>
        $"{BaseSystemPrompt}\n\n{Toolbox.AnswerInstructions(Today, results)}";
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
    /// Runs one call. Wrong arguments and data source outages come back as an unsuccessful result the model
    /// can explain, never as an exception.
    /// </summary>
    /// <exception cref="OperationCanceledException">The request was cancelled.</exception>
    Task<ChatToolResult> RunAsync(ChatToolCall toolCall, CancellationToken cancellationToken);
}
