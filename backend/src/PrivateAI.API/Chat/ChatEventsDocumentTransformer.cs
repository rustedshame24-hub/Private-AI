using System.Text.Json.Nodes;
using Microsoft.AspNetCore.OpenApi;
using Microsoft.OpenApi;

namespace PrivateAI.API.Chat;

/// <summary>
/// Describes what POST /api/chat streams as what it is: one event, which is any of the <see cref="ChatEvents"/>. OpenAPI 3.1 has no
/// way to say that there are many, which the operation's description does.
/// </summary>
internal sealed class ChatEventsDocumentTransformer : IOpenApiDocumentTransformer
{
    public Task TransformAsync(OpenApiDocument document, OpenApiDocumentTransformerContext context, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(document);

        if (document.Components?.Schemas is { } schemas
            && schemas.TryGetValue(nameof(ChatEvents), out var described)
            && described is OpenApiSchema { Properties: { } events } schema)
        {
            schema.OneOf = [.. events.Select(item => Event(item.Key, item.Value))];
            schema.Type = null;
            schema.Required = null;
            schema.Properties = null;
        }

        return Task.CompletedTask;
    }

    private static OpenApiSchema Event(string name, IOpenApiSchema data) => new()
    {
        Type = JsonSchemaType.Object,
        Required = new HashSet<string> { "event", "data" },
        Properties = new Dictionary<string, IOpenApiSchema>
        {
            ["event"] = new OpenApiSchema { Type = JsonSchemaType.String, Enum = [JsonValue.Create(name)] },
            ["data"] = data,
        },
    };
}
