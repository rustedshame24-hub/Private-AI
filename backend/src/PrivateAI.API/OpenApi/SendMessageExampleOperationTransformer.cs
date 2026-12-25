using System.Text.Json.Nodes;
using Microsoft.AspNetCore.OpenApi;
using Microsoft.OpenApi;
using PrivateAI.Chat.Application;

namespace PrivateAI.API.OpenApi;

/// <summary>
/// Gives POST /api/chat a request example that works as-is. Without it Swagger pre-fills
/// placeholders ("string", a random GUID) that the API rejects with 400 or 404.
/// </summary>
internal sealed class SendMessageExampleOperationTransformer(ChatOptions options) : IOpenApiOperationTransformer
{
    private const string OperationId = "SendMessage";
    private const string JsonContentType = "application/json";
    private const string ExampleMessage = "Halo, nama saya Budi. Jawab singkat saja.";

    public Task TransformAsync(
        OpenApiOperation operation, OpenApiOperationTransformerContext context, CancellationToken cancellationToken)
    {
        if (operation.OperationId != OperationId
            || operation.RequestBody?.Content is not { } content
            || !content.TryGetValue(JsonContentType, out var body)
            || body is null)
        {
            return Task.CompletedTask;
        }

        // No conversationId: leaving it out starts a new conversation.
        body.Example = new JsonObject
        {
            ["message"] = ExampleMessage,
            ["model"] = options.DefaultModel,
        };

        return Task.CompletedTask;
    }
}
