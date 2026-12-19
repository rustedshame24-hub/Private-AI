using PrivateAI.Application.Attendance;
using PrivateAI.Application.Conversations;
using PrivateAI.Application.Knowledge;
using PrivateAI.Domain.Conversations;

namespace PrivateAI.Application.Chat;

/// <summary>
/// Use case "the user sends a chat message": check the input, look up the documents when asked to, save the
/// question, and prepare the model's answer with the passages and history that fit its context window.
/// </summary>
public sealed class SendChatMessageHandler(
    IConversationRepository repository,
    IChatModel chatModel,
    ChatActivity chatActivity,
    SearchKnowledgeHandler knowledgeSearch,
    AttendanceToolbox attendanceTools,
    ChatOptions options,
    KnowledgeOptions knowledgeOptions,
    TimeProvider timeProvider)
{
    public async Task<StartReplyOutcome> StartAsync(SendChatMessageCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);

        if (Validate(command, out var model) is { } invalid)
        {
            return invalid;
        }

        Conversation? existing = null;
        if (command.ConversationId is { } conversationId)
        {
            existing = await repository.GetAsync(conversationId, cancellationToken);
            if (existing is null)
            {
                return new ConversationNotFound(conversationId);
            }
        }

        // Looked up before anything is saved: if the embedding model or the index is down, the request
        // fails (503) and the conversation is unchanged, so the user can simply try again.
        var knowledge = command.UseKnowledge ? await BuildKnowledgePromptAsync(command.Message!, cancellationToken) : null;
        if (knowledge is null && command.UseKnowledge)
        {
            return new InvalidChatInput(
                "message", "Message is too long to answer from the documents. Shorten it, or turn off document search.");
        }

        var now = timeProvider.GetUtcNow();
        var conversation = existing ?? Conversation.Start(command.Message!, now);
        if (existing is null)
        {
            repository.Add(conversation);
        }
        else
        {
            conversation.AddUserMessage(command.Message!, now);
        }

        // Saved before asking the model, so the question survives even when the model fails.
        await repository.SaveChangesAsync(cancellationToken);

        var tools = command.UseAttendance
            ? new ToolUse(attendanceTools, options.SystemPrompt, DateOnly.FromDateTime(timeProvider.GetLocalNow().DateTime))
            : null;
        var systemPrompt = knowledge?.SystemPrompt ?? tools?.ChoosingPrompt ?? options.SystemPrompt;
        var historyBudget = options.HistoryTokenBudget - (tools?.Toolbox.ReservedTokens ?? 0);
        var request = new ChatRequest(
            model,
            ChatContext.Build(systemPrompt, conversation.Messages, historyBudget),
            options.ContextWindowTokens,
            tools?.Toolbox.Tools);
        return new ReplyStarted(new PendingReply(
            conversation, request, chatModel, repository, chatActivity, timeProvider, knowledge?.Sources, tools));
    }

    /// <summary>
    /// Searches the documents for the message and builds the system prompt with what was found.
    /// Returns <c>null</c> when passages were found but none fits next to the message.
    /// </summary>
    private async Task<KnowledgePrompt?> BuildKnowledgePromptAsync(string message, CancellationToken cancellationToken)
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
        return results.Count > 0 && prompt.Sources.Count == 0 ? null : prompt;
    }

    private InvalidChatInput? Validate(SendChatMessageCommand command, out string model)
    {
        model = string.IsNullOrWhiteSpace(command.Model) ? options.DefaultModel : command.Model;

        if (string.IsNullOrWhiteSpace(command.Message))
        {
            return new InvalidChatInput("message", "Message must not be empty.");
        }

        if (command.Message.Length > options.MaxMessageLength)
        {
            return new InvalidChatInput("message", $"Message must be at most {options.MaxMessageLength} characters.");
        }

        if (command.UseKnowledge && command.UseAttendance)
        {
            return new InvalidChatInput(
                "useAttendance", "Choose either useKnowledge (documents) or useAttendance (attendance data), not both.");
        }

        if (!options.AllowedModels.Contains(model, StringComparer.Ordinal))
        {
            return new InvalidChatInput(
                "model", $"Model '{model}' is not available. Choose one of: {string.Join(", ", options.AllowedModels)}.");
        }

        return null;
    }
}
