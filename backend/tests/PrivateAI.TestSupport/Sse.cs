using System.Text.Json;

namespace PrivateAI.TestSupport;

/// <summary>Reads a Server-Sent Events body: blocks separated by a blank line, each with "event:" and "data:".</summary>
public static class Sse
{
    private const string EventPrefix = "event: ";
    private const string DataPrefix = "data: ";

    public static IReadOnlyList<SseEvent> Parse(string body) =>
        [.. body.Replace("\r\n", "\n", StringComparison.Ordinal)
            .Split("\n\n", StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Select(ParseBlock)];

    private static SseEvent ParseBlock(string block)
    {
        var lines = block.Split('\n');
        var name = lines.Single(line => line.StartsWith(EventPrefix, StringComparison.Ordinal))[EventPrefix.Length..];
        var data = lines.Single(line => line.StartsWith(DataPrefix, StringComparison.Ordinal))[DataPrefix.Length..];
        using var json = JsonDocument.Parse(data);
        return new SseEvent(name, json.RootElement.Clone());
    }
}

public sealed record SseEvent(string Name, JsonElement Data);
