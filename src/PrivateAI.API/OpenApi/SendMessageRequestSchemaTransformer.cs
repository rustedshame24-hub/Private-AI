using Microsoft.AspNetCore.OpenApi;
using Microsoft.OpenApi;
using PrivateAI.API.Contracts;
using PrivateAI.Application.Chat;

namespace PrivateAI.API.OpenApi;

/// <summary>
/// Describes each field of POST /api/chat in Swagger using the real settings, so the allowed
/// models and the message limit shown there always match appsettings.json.
/// </summary>
internal sealed class SendMessageRequestSchemaTransformer(ChatOptions options) : IOpenApiSchemaTransformer
{
    public Task TransformAsync(
        OpenApiSchema schema, OpenApiSchemaTransformerContext context, CancellationToken cancellationToken)
    {
        if (context.JsonTypeInfo.Type != typeof(SendMessageRequest))
        {
            return Task.CompletedTask;
        }

        Describe(schema, "conversationId",
            "Conversation to continue (the conversationId from an earlier 'conversation' event). " +
            "Leave it out to start a new conversation.");
        Describe(schema, "message",
            $"What the user typed. Required, at most {options.MaxMessageLength} characters.");
        Describe(schema, "model",
            $"Model that answers. Leave it out for the default ({options.DefaultModel}). " +
            $"Allowed: {string.Join(", ", options.AllowedModels)}.");
        Describe(schema, "useKnowledge",
            "true: answer from the uploaded documents. A 'sources' event lists the passages found, and the reply " +
            "cites them as [1], [2]; when none is relevant the reply says the documents do not contain it. " +
            "Leave it out or false for a normal chat.");
        Describe(schema, "useAttendance",
            "true: the model may look up attendance in the HR system (by employee number or name, department and " +
            "dates). A 'toolCall' event shows each lookup; the reply answers from what the HR system returned. " +
            "Cannot be combined with useKnowledge. Leave it out or false for a normal chat.");

        return Task.CompletedTask;
    }

    private static void Describe(OpenApiSchema schema, string propertyName, string description)
    {
        if (schema.Properties?.TryGetValue(propertyName, out var property) == true && property is OpenApiSchema editable)
        {
            editable.Description = description;
        }
    }
}
