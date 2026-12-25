using PrivateAI.SharedKernel.Tools;

namespace PrivateAI.Chat.Application;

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
