using PrivateAI.SharedKernel.Chat;
using PrivateAI.SharedKernel.Messaging;
using PrivateAI.Sources.Connectors;

namespace PrivateAI.Chat.Application.SendChatMessage;

/// <summary>A message within the length limit, at most one answer source that exists, and an allowed model.</summary>
public sealed class SendChatMessageValidator(ChatOptions options, IConnectorRegistry connectors) : IInputValidator<SendChatMessageCommand>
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

        if (new[] { message.UseKnowledge, message.UseAttendance, message.UseEmployees }.Count(used => used) > 1)
        {
            return new InvalidInput(
                message.UseEmployees ? "useEmployees" : "useAttendance",
                "Choose one answer source: useKnowledge (documents), useAttendance (attendance data) or useEmployees (employee data).");
        }

        return ValidateSource(message) ?? ValidateModel(message);
    }

    /// <summary>The source must exist, and an older flag next to it must not name another one.</summary>
    private InvalidInput? ValidateSource(SendChatMessageCommand message)
    {
        if (message.Source is null)
        {
            return null;
        }

        var named = RequestedSource.ByName(message.Source);
        if (named?.ConnectorId is { } connectorId && connectors.Sources.All(connector => connector.Id != connectorId))
        {
            string[] names = [.. AnswerSourceNames.All, .. connectors.Sources.Select(connector => connector.Id)];
            return new InvalidInput("source", $"Source must be one of: {string.Join(", ", names)}.");
        }

        return RequestedSource.ByFlag(message) is { } flagged && flagged != named
            ? new InvalidInput(
                "source", "source and useKnowledge, useAttendance or useEmployees name different answer sources. Send only source.")
            : null;
    }

    private InvalidInput? ValidateModel(SendChatMessageCommand message) =>
        string.IsNullOrWhiteSpace(message.Model) || options.AllowedModels.Contains(message.Model, StringComparer.Ordinal)
            ? null
            : new InvalidInput(
                "model", $"Model '{message.Model}' is not available. Choose one of: {string.Join(", ", options.AllowedModels)}.");
}
