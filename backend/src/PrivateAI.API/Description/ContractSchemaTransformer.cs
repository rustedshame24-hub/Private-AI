using System.Reflection;
using System.Text.Json.Nodes;
using Microsoft.AspNetCore.OpenApi;
using Microsoft.OpenApi;

namespace PrivateAI.API.Description;

/// <summary>Makes the schemas say as much as the contracts do: the web app's types are made from them.</summary>
internal sealed class ContractSchemaTransformer : IOpenApiSchemaTransformer
{
    private const JsonSchemaType Number = JsonSchemaType.Integer | JsonSchemaType.Number;

    public Task TransformAsync(OpenApiSchema schema, OpenApiSchemaTransformerContext context, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(schema);
        ArgumentNullException.ThrowIfNull(context);

        // A number may also be sent as text, but the API never answers with one, and nobody should have to handle that.
        if (schema.Type is { } type && (type & Number) != 0 && type.HasFlag(JsonSchemaType.String))
        {
            schema.Type = type & ~JsonSchemaType.String;
            schema.Pattern = null;
        }

        if (WordsOf(context) is { } words)
        {
            var text = schema.Items as OpenApiSchema ?? schema;
            text.Enum = [.. words.Select(word => (JsonNode)JsonValue.Create(word))];
        }

        return Task.CompletedTask;
    }

    private static IReadOnlyList<string>? WordsOf(OpenApiSchemaTransformerContext context)
    {
        if (context.JsonPropertyInfo is not { } property)
        {
            return null;
        }

        ICustomAttributeProvider?[] places = [property.AttributeProvider, property.AssociatedParameter?.AttributeProvider];
        return places.OfType<ICustomAttributeProvider>()
            .SelectMany(place => place.GetCustomAttributes(typeof(WordsAttribute), inherit: false))
            .Cast<WordsAttribute>()
            .FirstOrDefault()?.Words;
    }
}
