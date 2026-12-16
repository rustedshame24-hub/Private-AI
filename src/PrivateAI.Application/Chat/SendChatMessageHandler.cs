using PrivateAI.Application.Conversations;
using PrivateAI.Domain.Conversations;

namespace PrivateAI.Application.Chat;

/// <summary>
/// Use case "the user sends a chat message": check the input, save the question, and prepare the
/// model's answer with the conversation history that fits its context window.
/// </summary>
public sealed class SendChatMessageHandler(
    IConversationRepository repository,
    IChatModel chatModel,
    ChatOptions options,
    TimeProvider timeProvider)
{
    public async Task<StartReplyOutcome> StartAsync(SendChatMessageCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);

        if (Validate(command, out var model) is { } invalid)
        {
            return invalid;
        }

        var now = timeProvider.GetUtcNow();
        Conversation conversation;
        if (command.ConversationId is { } conversationId)
        {
            var existing = await repository.GetAsync(conversationId, cancellationToken);
            if (existing is null)
            {
                return new ConversationNotFound(conversationId);
            }

            conversation = existing;
            conversation.AddUserMessage(command.Message!, now);
        }
        else
        {
            conversation = Conversation.Start(command.Message!, now);
            repository.Add(conversation);
        }

        // Saved before asking the model, so the question survives even when the model fails.
        await repository.SaveChangesAsync(cancellationToken);

        var request = new ChatRequest(
            model, ChatContext.Build(options.SystemPrompt, conversation.Messages, options.HistoryTokenBudget));
        return new ReplyStarted(new PendingReply(conversation, request, chatModel, repository, timeProvider));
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

        if (!options.AllowedModels.Contains(model, StringComparer.Ordinal))
        {
            return new InvalidChatInput(
                "model", $"Model '{model}' is not available. Choose one of: {string.Join(", ", options.AllowedModels)}.");
        }

        return null;
    }
}
