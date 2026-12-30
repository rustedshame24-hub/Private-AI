using System.Diagnostics;
using PrivateAI.Chat.Application.Sources;
using PrivateAI.Chat.Domain;
using PrivateAI.SharedKernel.Chat;

namespace PrivateAI.Chat.Application;

/// <summary>The first request of a reply from one answer source, the passages it may cite, and its tools.</summary>
/// <param name="Request">System prompt, history and settings for the model's first round.</param>
/// <param name="Sources">The document passages in the system prompt; <c>null</c> unless the answer comes from passages.</param>
/// <param name="Tools">The answer source's tools; <c>null</c> when it has none.</param>
/// <param name="Question">What the source looked for instead of the message as typed; <c>null</c> when it is the same.</param>
internal sealed record PreparedReply(ChatRequest Request, IReadOnlyList<MessageSource>? Sources, ToolUse? Tools, string? Question);

/// <summary>
/// Builds the model's first request from what an answer source prepared: its tools, its passages or its instructions,
/// each with the history that fits next to it.
/// </summary>
public sealed class ReplyRequests(AnswerSources sources, ChatOptions options, TimeProvider timeProvider)
{
    /// <param name="hint">What the source already found for the last message, before it was chosen; <c>null</c> when it was not asked.</param>
    /// <param name="goesOnFrom">The question the last message may go on from, for a source that looks for the two together.</param>
    internal async Task<PreparedReply> PrepareAsync(
        Conversation conversation, string model, IAnswerSource source, SourceHint? hint, string? goesOnFrom, CancellationToken cancellationToken)
    {
        var question = new SourceQuestion(conversation.Messages[^1].Content, hint, await sources.OfferedAsync(cancellationToken), goesOnFrom);
        var answer = await source.PrepareAsync(question, cancellationToken);
        var tools = answer is ToolAnswer { Toolbox: var toolbox }
            ? new ToolUse(toolbox, options.SystemPrompt, DateOnly.FromDateTime(timeProvider.GetLocalNow().DateTime))
            : null;
        var passageAnswer = answer as PassageAnswer;
        var passages = passageAnswer?.Prompt;
        var systemPrompt = answer switch
        {
            ToolAnswer => tools!.ChoosingPrompt,
            PassageAnswer => passages!.SystemPrompt,
            PromptAnswer { Instructions: null } => options.SystemPrompt,
            PromptAnswer prompt => $"{options.SystemPrompt}\n\n{prompt.Instructions}",
            _ => throw new UnreachableException($"Unhandled way of answering {answer.GetType().Name}."),
        };
        var historyBudget = options.HistoryTokenBudget - (tools?.Toolbox.ReservedTokens ?? 0);
        var request = new ChatRequest(
            model,
            ChatContext.Build(systemPrompt, conversation.Messages, historyBudget, passageAnswer?.AskedAs),
            options.ContextWindowTokens,
            tools?.Toolbox.Tools,
            options.ThinkFor(model),
            options.Temperature);
        return new PreparedReply(request, passages?.Sources, tools, passageAnswer?.Question);
    }
}
