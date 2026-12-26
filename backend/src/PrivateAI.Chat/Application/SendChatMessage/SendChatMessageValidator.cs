using PrivateAI.SharedKernel.Chat;
using PrivateAI.SharedKernel.Messaging;

namespace PrivateAI.Chat.Application.SendChatMessage;

/// <summary>A message within the length limit, an answer source that exists, and an allowed model.</summary>
public sealed class SendChatMessageValidator(ChatOptions options, AnswerSources sources) : IInputValidator<SendChatMessageCommand>
{
    public InvalidInput? Validate(SendChatMessageCommand message)
    {
        ArgumentNullException.ThrowIfNull(message);

        if (string.IsNullOrWhiteSpace(message.Message))
        {
            return new InvalidInput("message", "Message must not be empty.");
        }

        if (message.Message.Length > options.MaxMessageLength)
        {
            return new InvalidInput("message", $"Message must be at most {options.MaxMessageLength} characters.");
        }

        return ValidateSource(message) ?? ValidateModel(message);
    }

    private InvalidInput? ValidateSource(SendChatMessageCommand message)
    {
        string[] names = [SourceId.Auto, .. sources.All.Select(source => source.Info.Id.Value)];
        return message.Source is null || names.Contains(message.Source, StringComparer.Ordinal)
            ? null
            : new InvalidInput("source", $"Source must be one of: {string.Join(", ", names)}.");
    }

    private InvalidInput? ValidateModel(SendChatMessageCommand message) =>
        string.IsNullOrWhiteSpace(message.Model) || options.AllowedModels.Contains(message.Model, StringComparer.Ordinal)
            ? null
            : new InvalidInput(
                "model", $"Model '{message.Model}' is not available. Choose one of: {string.Join(", ", options.AllowedModels)}.");
}
