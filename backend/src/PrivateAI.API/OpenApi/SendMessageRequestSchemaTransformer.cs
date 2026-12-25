using Microsoft.AspNetCore.OpenApi;
using Microsoft.OpenApi;
using PrivateAI.API.Contracts;
using PrivateAI.Chat.Application;
using PrivateAI.SharedKernel.Chat;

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
        Describe(schema, "source",
            $"Where the answer comes from: {string.Join(", ", AnswerSourceNames.All)}. Leave it out or 'auto' to let the " +
            "model choose in a short round first; the 'source' event says what was chosen and how. 'documents' answers " +
            "from the uploaded documents (a 'sources' event lists the passages, cited as [1], [2]); 'attendance' and " +
            "'employees' let the model look the data up in the HR system (a 'toolCall' event shows each lookup); " +
            "'chat' answers from the model alone. The id of a system registered by a connector file is accepted too: the " +
            "model looks the data up with that system's tools.");
        Describe(schema, "useKnowledge", "Older way to choose the documents: the same as source 'documents'.");
        Describe(schema, "useAttendance", "Older way to choose attendance: the same as source 'attendance'.");
        Describe(schema, "useEmployees",
            "Older way to choose the employees: the same as source 'employees'. At most one of the three flags; a flag " +
            "naming another source than 'source' is refused.");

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
