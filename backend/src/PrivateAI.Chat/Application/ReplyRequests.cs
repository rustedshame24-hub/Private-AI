using System.Diagnostics;
using PrivateAI.Chat.Application.Sources;
using PrivateAI.Chat.Domain;
using PrivateAI.SharedKernel.Chat;

namespace PrivateAI.Chat.Application;

/// <summary>The first request of a reply from one answer source, the passages it may cite, and its tools.</summary>
/// <param name="Request">System prompt, history and settings for the model's first round.</param>
/// <param name="Sources">The document passages in the system prompt; <c>null</c> unless the answer comes from passages.</param>
/// <param name="Tools">The answer source's tools; <c>null</c> when it has none.</param>
internal sealed record PreparedReply(ChatRequest Request, IReadOnlyList<MessageSource>? Sources, ToolUse? Tools);

/// <summary>
/// Builds the model's first request from what an answer source prepared: its tools, its passages or its instructions,
/// each with the history that fits next to it.
/// </summary>
public sealed class ReplyRequests(AnswerSources sources, ChatOptions options, TimeProvider timeProvider)
{
    /// <param name="hint">What the source already found for the last message, before it was chosen; <c>null</c> when it was not asked.</param>
    internal async Task<PreparedReply> PrepareAsync(
        Conversation conversation, string model, IAnswerSource source, SourceHint? hint, CancellationToken cancellationToken)
    {
        var question = new SourceQuestion(conversation.Messages[^1].Content, hint, await sources.OfferedAsync(cancellationToken));
        var answer = await source.PrepareAsync(question, cancellationToken);
        var tools = answer is ToolAnswer { Toolbox: var toolbox }
            ? new ToolUse(toolbox, options.SystemPrompt, DateOnly.FromDateTime(timeProvider.GetLocalNow().DateTime))
            : null;
        var passages = (answer as PassageAnswer)?.Prompt;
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
            ChatContext.Build(systemPrompt, conversation.Messages, historyBudget),
            options.ContextWindowTokens,
            tools?.Toolbox.Tools,
            options.ThinkFor(model),
            options.Temperature);
        return new PreparedReply(request, passages?.Sources, tools);
    }
}
