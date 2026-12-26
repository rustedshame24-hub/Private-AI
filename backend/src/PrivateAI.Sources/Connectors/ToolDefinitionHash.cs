using System.Security.Cryptography;
using System.Text.Json;
using PrivateAI.SharedKernel.Tools;

namespace PrivateAI.Sources.Connectors;

/// <summary>
/// The fingerprint of a tool's definition: SHA-256 over its name, description, parameter schema and result schema,
/// written as canonical JSON. The model reads a tool's description, so a changed description could carry
/// instructions: a tool is only offered while its fingerprint is the one pinned in the connector file.
/// </summary>
public static class ToolDefinitionHash
{
    /// <summary>The fingerprint of a tool written in this application, over the same parts.</summary>
    public static string Compute(ChatTool tool)
    {
        ArgumentNullException.ThrowIfNull(tool);

        var parameters = JsonSerializer.SerializeToElement(
            tool.Parameters.Select(parameter => new { parameter.Name, parameter.Description, parameter.Required }));
        return Compute(new RemoteTool(tool.Name, tool.Description, parameters, OutputSchema: null));
    }

    public static string Compute(RemoteTool tool)
    {
        ArgumentNullException.ThrowIfNull(tool);

        using var buffer = new MemoryStream();
        using (var writer = new Utf8JsonWriter(buffer))
        {
            writer.WriteStartObject();
            writer.WriteString("name", tool.Name);
            writer.WriteString("description", tool.Description);
            writer.WritePropertyName("inputSchema");
            WriteCanonical(writer, tool.InputSchema);
            writer.WritePropertyName("outputSchema");
            if (tool.OutputSchema is { } output)
            {
                WriteCanonical(writer, output);
            }
            else
            {
                writer.WriteNullValue();
            }

            writer.WriteEndObject();
        }

        return Convert.ToHexStringLower(SHA256.HashData(buffer.ToArray()));
    }

    // The same JSON gives the same bytes: object properties in name order, no white space. Array items keep their
    // order, which can mean something.
    private static void WriteCanonical(Utf8JsonWriter writer, JsonElement element)
    {
        switch (element.ValueKind)
        {
            case JsonValueKind.Object:
                writer.WriteStartObject();
                foreach (var property in element.EnumerateObject().OrderBy(property => property.Name, StringComparer.Ordinal))
                {
                    writer.WritePropertyName(property.Name);
                    WriteCanonical(writer, property.Value);
                }

                writer.WriteEndObject();
                break;
            case JsonValueKind.Array:
                writer.WriteStartArray();
                foreach (var item in element.EnumerateArray())
                {
                    WriteCanonical(writer, item);
                }

                writer.WriteEndArray();
                break;
            default:
                element.WriteTo(writer);
                break;
        }
    }
}
