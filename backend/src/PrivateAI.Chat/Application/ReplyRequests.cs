using System.Diagnostics;
using PrivateAI.Chat.Application.Sources;
using PrivateAI.Chat.Domain;
using PrivateAI.SharedKernel.Chat;

namespace PrivateAI.Chat.Application;

/// <summary>A reply from one answer source, as far as it is known before the model writes.</summary>
/// <param name="Sources">The document passages it may cite; <c>null</c> unless the answer comes from passages.</param>
/// <param name="Question">What the source looked for instead of the message as typed; <c>null</c> when it is the same.</param>
internal abstract record PreparedReply(IReadOnlyList<MessageSource>? Sources, string? Question)
{
    /// <summary>The earlier conversations it may refer to; <c>null</c> unless the answer comes from those.</summary>
    public IReadOnlyList<EarlierConversation>? Conversations { get; init; }

    /// <summary>What it has to do with the notes of the user; <c>null</c> when nothing.</summary>
    public NotesOfReply? Notes { get; init; }

    /// <summary>Why not every note could be looked at, for the caller to log.</summary>
    public Exception? NotesFailure { get; init; }
}

/// <summary>The model writes it.</summary>
/// <param name="Request">System prompt, history and settings for the model's first round.</param>
/// <param name="Tools">The answer source's tools; <c>null</c> when it has none.</param>
/// <param name="SummarisedMessages">How many messages the request has a summary of; <c>null</c> when it has none.</param>
internal sealed record ModelReply(
    ChatRequest Request, IReadOnlyList<MessageSource>? Sources, ToolUse? Tools, string? Question, int? SummarisedMessages)
    : PreparedReply(Sources, Question)
{
    /// <summary>The numbered texts the answer is held against; <c>null</c> when it is not written from any.</summary>
    public IReadOnlyList<CitedText>? Cited { get; init; }

    /// <summary>What the notes say that the model read; empty without one.</summary>
    public string Remembered { get; init; } = "";
}

/// <summary>The application wrote it already.</summary>
/// <param name="IsFound">Whether it answers the question, and does not say that there is nothing to answer it with.</param>
internal sealed record WrittenReply(string Text, bool IsFound, IReadOnlyList<MessageSource>? Sources, string? Question) : PreparedReply(Sources, Question);

/// <summary>
/// Builds the model's first request from what an answer source prepared: its tools, its passages, its excerpts or its instructions,
/// each with the history that fits next to it, a summary of what does not, and what the user wants to be remembered.
/// </summary>
public sealed class ReplyRequests(AnswerSources sources, IRememberedNotes remembered, ChatOptions options, TimeProvider timeProvider)
{
    /// <param name="hint">What the source already found for the last message, before it was chosen; <c>null</c> when it was not asked.</param>
    /// <param name="goesOnFrom">The question the last message may go on from, for a source that looks for the two together.</param>
    /// <param name="about">What the last message is about (<see cref="MessageContext.About"/>), to find the notes that matter for it.</param>
    /// <param name="isTried">Whether nothing of it is saved (<see cref="PendingReply.IsTried"/>).</param>
    internal async Task<PreparedReply> PrepareAsync(
        Conversation conversation, string model, IAnswerSource source, SourceHint? hint, string? goesOnFrom, string about, bool isTried, CancellationToken cancellationToken)
    {
        var notes = !isTried && source.Notes != NoteReading.Never
            ? await remembered.FindAsync(about, source.Notes, cancellationToken)
            : null;
        var aboutUser = notes is { Instructions.Length: > 0 } ? $"\n\n{notes.Instructions}" : "";
        var howToAnswer = notes is { AfterQuestion.Length: > 0 } ? $"\n\n{notes.AfterQuestion}" : "";
        var message = conversation.Messages[^1].Content;
        var question = new SourceQuestion(
            message,
            hint,
            await sources.OfferedAsync(cancellationToken),
            goesOnFrom,
            conversation.Id,
            options.HistoryTokenBudget - ChatContext.EstimateTokens(options.SystemPrompt) - ChatContext.EstimateTokens(aboutUser + howToAnswer),
            isTried);
        var answer = await source.PrepareAsync(question, cancellationToken);
        if (answer is WrittenAnswer written)
        {
            return new WrittenReply(written.Text, written.IsFound, written is { Conversations: null, Notes: null } ? [] : null, written.Question)
            {
                Conversations = written.Conversations,
                Notes = written.Notes,
            };
        }

        var tools = answer is ToolAnswer { Toolbox: var toolbox }
            ? new ToolUse(toolbox, options.SystemPrompt, DateOnly.FromDateTime(timeProvider.GetLocalNow().DateTime))
            : null;
        var passages = answer as PassageAnswer;
        var earlier = answer as ConversationAnswer;
        var systemPrompt = answer switch
        {
            ToolAnswer => tools!.ChoosingPrompt,
            PassageAnswer => passages!.Prompt.SystemPrompt,
            ConversationAnswer => $"{options.SystemPrompt}\n\n{earlier!.Instructions}",
            PromptAnswer { Instructions: null } => options.SystemPrompt,
            PromptAnswer prompt => $"{options.SystemPrompt}\n\n{prompt.Instructions}",
            _ => throw new UnreachableException($"Unhandled way of answering {answer.GetType().Name}."),
        };
        systemPrompt += aboutUser;
        var asked = passages?.AskedAs ?? earlier?.AskedAs;
        var historyBudget = options.HistoryTokenBudget - (tools?.Toolbox.ReservedTokens ?? 0);
        // A question for tools is sent alone, without the history and so without what stands for it.
        var history = ChatContext.Build(
            systemPrompt,
            conversation.Messages,
            historyBudget,
            howToAnswer.Length == 0 ? asked : $"{asked ?? message}{howToAnswer}",
            tools is null ? conversation.Summary : null);
        var request = new ChatRequest(
            model,
            history.Turns,
            options.ContextWindowTokens,
            tools?.Toolbox.Tools,
            options.ThinkFor(model),
            options.Temperature);
        return new ModelReply(request, passages?.Prompt.Sources, tools, passages?.Question ?? earlier?.Question, history.SummarisedMessages)
        {
            Conversations = earlier?.Excerpts.Select(excerpt => excerpt.Conversation).ToList(),
            Notes = notes is { Ids.Count: > 0 } ? new NotesOfReply(notes.Ids) : null,
            NotesFailure = notes?.Failure,
            Remembered = notes?.Said ?? "",
            Cited = passages?.Prompt.Sources.Select(CitedText.Of).ToList() ?? earlier?.Excerpts.Select(CitedText.Of).ToList(),
        };
    }
}
