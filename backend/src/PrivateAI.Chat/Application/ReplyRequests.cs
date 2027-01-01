using System.Diagnostics;
using PrivateAI.Chat.Application.Sources;
using PrivateAI.Chat.Domain;
using PrivateAI.SharedKernel.Chat;

namespace PrivateAI.Chat.Application;

/// <summary>A reply from one answer source, as far as it is known before the model writes.</summary>
/// <param name="Sources">The document passages it may cite; <c>null</c> unless the answer comes from passages.</param>
/// <param name="Question">What the source looked for instead of the message as typed; <c>null</c> when it is the same.</param>
internal abstract record PreparedReply(IReadOnlyList<MessageSource>? Sources, string? Question);

/// <summary>The model writes it.</summary>
/// <param name="Request">System prompt, history and settings for the model's first round.</param>
/// <param name="Tools">The answer source's tools; <c>null</c> when it has none.</param>
/// <param name="SummarisedMessages">How many messages the request has a summary of; <c>null</c> when it has none.</param>
internal sealed record ModelReply(
    ChatRequest Request, IReadOnlyList<MessageSource>? Sources, ToolUse? Tools, string? Question, int? SummarisedMessages)
    : PreparedReply(Sources, Question);

/// <summary>The application wrote it already.</summary>
internal sealed record WrittenReply(string Text, IReadOnlyList<MessageSource> Sources, string? Question) : PreparedReply(Sources, Question);

/// <summary>
/// Builds the model's first request from what an answer source prepared: its tools, its passages or its instructions,
/// each with the history that fits next to it, and a summary of what does not.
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
        if (answer is NotInDocuments nothing)
        {
            return new WrittenReply(nothing.Text, [], nothing.Question);
        }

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
        // A question for tools is sent alone, without the history and so without what stands for it.
        var history = ChatContext.Build(
            systemPrompt, conversation.Messages, historyBudget, passageAnswer?.AskedAs, tools is null ? conversation.Summary : null);
        var request = new ChatRequest(
            model,
            history.Turns,
            options.ContextWindowTokens,
            tools?.Toolbox.Tools,
            options.ThinkFor(model),
            options.Temperature);
        return new ModelReply(request, passages?.Sources, tools, passageAnswer?.Question, history.SummarisedMessages);
    }
}
