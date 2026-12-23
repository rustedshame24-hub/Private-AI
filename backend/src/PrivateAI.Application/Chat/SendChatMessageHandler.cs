using PrivateAI.Application.Attendance;
using PrivateAI.Application.Conversations;
using PrivateAI.Application.Employees;
using PrivateAI.Application.Knowledge;
using PrivateAI.Domain.Conversations;

namespace PrivateAI.Application.Chat;

/// <summary>
/// Use case "the user sends a chat message": check the input, save the question, and prepare the model's answer.
/// Where the answer comes from is decided while it streams (<see cref="PendingReply"/>): the source the request
/// names, or the one the model picks.
/// </summary>
public sealed class SendChatMessageHandler(
    IConversationRepository repository,
    IChatModel chatModel,
    ChatActivity chatActivity,
    SearchKnowledgeHandler knowledgeSearch,
    IKnowledgeDocumentRepository documents,
    AttendanceToolbox attendanceTools,
    EmployeeToolbox employeeTools,
    ChatOptions options,
    KnowledgeOptions knowledgeOptions,
    TimeProvider timeProvider)
{
    public async Task<StartReplyOutcome> StartAsync(SendChatMessageCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);

        if (Validate(command, out var model, out var requestedSource) is { } invalid)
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

        var requests = new ReplyRequests(knowledgeSearch, documents, attendanceTools, employeeTools, options, knowledgeOptions, timeProvider);
        return new ReplyStarted(new PendingReply(
            conversation,
            model,
            requestedSource,
            requests,
            new AnswerSourcePicker(chatModel, options),
            chatModel,
            repository,
            chatActivity,
            timeProvider));
    }

    private InvalidChatInput? Validate(SendChatMessageCommand command, out string model, out AnswerSource? requestedSource)
    {
        model = string.IsNullOrWhiteSpace(command.Model) ? options.DefaultModel : command.Model;
        requestedSource = null;

        if (string.IsNullOrWhiteSpace(command.Message))
        {
            return new InvalidChatInput("message", "Message must not be empty.");
        }

        if (command.Message.Length > options.MaxMessageLength)
        {
            return new InvalidChatInput("message", $"Message must be at most {options.MaxMessageLength} characters.");
        }

        if (new[] { command.UseKnowledge, command.UseAttendance, command.UseEmployees }.Count(used => used) > 1)
        {
            return new InvalidChatInput(
                command.UseEmployees ? "useEmployees" : "useAttendance",
                "Choose one answer source: useKnowledge (documents), useAttendance (attendance data) or useEmployees (employee data).");
        }

        if (ValidateSource(command, out requestedSource) is { } invalidSource)
        {
            return invalidSource;
        }

        if (!options.AllowedModels.Contains(model, StringComparer.Ordinal))
        {
            return new InvalidChatInput(
                "model", $"Model '{model}' is not available. Choose one of: {string.Join(", ", options.AllowedModels)}.");
        }

        return null;
    }

    /// <summary>
    /// The answer source the request names, by <see cref="SendChatMessageCommand.Source"/> or by an older flag;
    /// <c>null</c> to let the model choose. The two ways must not name different sources.
    /// </summary>
    private static InvalidChatInput? ValidateSource(SendChatMessageCommand command, out AnswerSource? requestedSource)
    {
        AnswerSource? flagged = command.UseKnowledge ? AnswerSource.Documents
            : command.UseAttendance ? AnswerSource.Attendance
            : command.UseEmployees ? AnswerSource.Employees
            : null;
        requestedSource = flagged;
        if (command.Source is null)
        {
            return null;
        }

        AnswerSource? named = null;
        if (command.Source != AnswerSourceNames.Auto)
        {
            if (!AnswerSourceNames.TryParse(command.Source, out var source))
            {
                return new InvalidChatInput("source", $"Source must be one of: {string.Join(", ", AnswerSourceNames.All)}.");
            }

            named = source;
        }

        if (flagged is not null && flagged != named)
        {
            return new InvalidChatInput(
                "source", "source and useKnowledge, useAttendance or useEmployees name different answer sources. Send only source.");
        }

        requestedSource = named;
        return null;
    }
}
