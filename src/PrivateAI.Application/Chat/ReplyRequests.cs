using PrivateAI.Application.Attendance;
using PrivateAI.Application.Employees;
using PrivateAI.Application.Knowledge;
using PrivateAI.Domain.Conversations;

namespace PrivateAI.Application.Chat;

/// <summary>The first request of a reply from one answer source, the passages it may cite, and its tools.</summary>
/// <param name="Request">System prompt, history and settings for the model's first round.</param>
/// <param name="Sources">The document passages in the system prompt; <c>null</c> unless the answer comes from the documents.</param>
/// <param name="Tools">The answer source's tools; <c>null</c> for plain chat and the documents.</param>
internal sealed record PreparedReply(ChatRequest Request, IReadOnlyList<MessageSource>? Sources, ToolUse? Tools);

/// <summary>Thrown when a message is so long that no document passage fits next to it in the context window.</summary>
public sealed class MessageTooLongForDocumentsException()
    : Exception("The message is too long to answer from the documents: no passage fits next to it. Shorten it.");

/// <summary>
/// Builds the model's first request for an answer source: the documents are searched and their passages put in the
/// system prompt, a source with tools gets its toolbox, plain chat gets the system prompt and what else can be asked. Each gets the history
/// that fits next to it.
/// </summary>
internal sealed class ReplyRequests(
    SearchKnowledgeHandler knowledgeSearch,
    IKnowledgeDocumentRepository documents,
    AttendanceToolbox attendanceTools,
    EmployeeToolbox employeeTools,
    ChatOptions options,
    KnowledgeOptions knowledgeOptions,
    TimeProvider timeProvider)
{
    /// <summary>Whether any document can be searched; when not, the answer source picker does not offer them.</summary>
    public Task<bool> DocumentsReadyAsync(CancellationToken cancellationToken) => documents.AnyReadyAsync(cancellationToken);

    /// <exception cref="MessageTooLongForDocumentsException">Passages were found, but none fits next to the message.</exception>
    /// <exception cref="EmbeddingModelException">The question could not be turned into a search vector.</exception>
    /// <exception cref="KnowledgeIndexException">The document index could not be searched.</exception>
    public async Task<PreparedReply> PrepareAsync(
        Conversation conversation, string model, AnswerSource source, CancellationToken cancellationToken)
    {
        var knowledge = source == AnswerSource.Documents
            ? await KnowledgePromptAsync(conversation.Messages[^1].Content, cancellationToken)
            : null;
        var tools = ToolboxFor(source) is { } toolbox
            ? new ToolUse(toolbox, options.SystemPrompt, DateOnly.FromDateTime(timeProvider.GetLocalNow().DateTime))
            : null;
        var systemPrompt = knowledge?.SystemPrompt ?? tools?.ChoosingPrompt ?? await PlainChatPromptAsync(cancellationToken);
        var historyBudget = options.HistoryTokenBudget - (tools?.Toolbox.ReservedTokens ?? 0);
        var request = new ChatRequest(
            model,
            ChatContext.Build(systemPrompt, conversation.Messages, historyBudget),
            options.ContextWindowTokens,
            tools?.Toolbox.Tools,
            options.ThinkFor(model),
            options.Temperature);
        return new PreparedReply(request, knowledge?.Sources, tools);
    }

    /// <summary>The configured system prompt and what else can be asked (<see cref="ChatCapabilities"/>).</summary>
    private async Task<string> PlainChatPromptAsync(CancellationToken cancellationToken) =>
        $"{options.SystemPrompt}\n\n{ChatCapabilities.Describe(await DocumentsReadyAsync(cancellationToken))}";

    /// <summary>Searches the documents for the message and builds the system prompt with what was found.</summary>
    private async Task<KnowledgePrompt> KnowledgePromptAsync(string message, CancellationToken cancellationToken)
    {
        var question = message.Trim();
        if (question.Length > knowledgeOptions.MaxQueryLength)
        {
            question = question[..knowledgeOptions.MaxQueryLength];
        }

        // The message was already checked and cut to the query limit, so the search cannot refuse it.
        var outcome = await knowledgeSearch.SearchAsync(new SearchKnowledgeQuery(question, Limit: null), cancellationToken);
        var results = outcome is KnowledgeSearchCompleted completed
            ? completed.Results
            : throw new InvalidOperationException($"The chat message was refused as a search query: {outcome}");

        var prompt = KnowledgeContext.Build(
            options.SystemPrompt, results, options.HistoryTokenBudget - ChatContext.EstimateTokens(message));
        return results.Count > 0 && prompt.Sources.Count == 0 ? throw new MessageTooLongForDocumentsException() : prompt;
    }

    private IChatToolbox? ToolboxFor(AnswerSource source) => source switch
    {
        AnswerSource.Attendance => attendanceTools,
        AnswerSource.Employees => employeeTools,
        _ => null,
    };
}
