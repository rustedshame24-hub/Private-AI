using System.Text.Json;
using PrivateAI.SharedKernel.Configuration;
using PrivateAI.Sources.Connectors.Rest;

namespace PrivateAI.Sources.Connectors;

/// <summary>Reads a connector file with the reader for its 'type'.</summary>
public static class ConnectorFileReader
{
    private static readonly JsonDocumentOptions Options = new() { CommentHandling = JsonCommentHandling.Skip, AllowTrailingCommas = true };

    /// <param name="promptFile">The text of a file of the customer folder, by its path in it; <c>null</c> when it is not there.</param>
    /// <exception cref="InvalidConfigurationException">The file cannot be used; the message says why, and on which line.</exception>
    public static ConnectorDefinition Read(string fileName, string json, Func<string, string?> promptFile) =>
        TypeOf(json) == RestConnectorReader.RestType
            ? RestConnectorReader.Read(fileName, json, promptFile)
            : McpConnectorReader.Read(fileName, json);

    /// <summary>The file's type; <c>null</c> when that cannot be read, and then the reader says what is wrong with the file.</summary>
    private static string? TypeOf(string json)
    {
        try
        {
            using var file = JsonDocument.Parse(json, Options);
            return file.RootElement.ValueKind == JsonValueKind.Object
                && file.RootElement.TryGetProperty("type", out var type)
                && type.ValueKind == JsonValueKind.String
                    ? type.GetString()
                    : null;
        }
        catch (JsonException)
        {
            return null;
        }
    }
}
