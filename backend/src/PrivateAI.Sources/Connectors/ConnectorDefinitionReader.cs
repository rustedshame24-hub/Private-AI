using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;
using PrivateAI.SharedKernel.Chat;

namespace PrivateAI.Sources.Connectors;

/// <summary>
/// Reads a connector file strictly: an unknown field, a missing value or a value out of range stops the start, and
/// every problem of the file is named at once. A connector that is wrong would otherwise fail later, in a chat.
/// </summary>
public static partial class ConnectorDefinitionReader
{
    public const string McpType = "mcp";

    private const int DefaultTimeoutSeconds = 10;
    private const int MinTimeoutSeconds = 1;
    private const int MaxTimeoutSeconds = 120;
    private const int MaxRetries = 3;
    private const int MaxFailuresBeforePause = 20;
    private const int MaxPauseSeconds = 3600;
    private const int DefaultMaxResultCharacters = 6000;
    private const int MinResultCharacters = 500;
    private const int MaxResultCharacters = 20_000;

    private static readonly JsonSerializerOptions Json = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
        ReadCommentHandling = JsonCommentHandling.Skip,
        AllowTrailingCommas = true,
    };

    /// <exception cref="ConnectorConfigurationException">The file cannot be used; the message says why.</exception>
    public static ConnectorDefinition Read(string fileName, string json)
    {
        FileContent? file;
        try
        {
            file = JsonSerializer.Deserialize<FileContent>(json, Json);
        }
        catch (JsonException exception)
        {
            throw new ConnectorConfigurationException($"Connector file '{fileName}' cannot be read: {exception.Message}");
        }

        if (file is null)
        {
            throw new ConnectorConfigurationException($"Connector file '{fileName}' is empty.");
        }

        var problems = new List<string>();
        Check(file, problems);
        if (problems.Count > 0)
        {
            throw new ConnectorConfigurationException(
                $"Connector file '{fileName}' cannot be used:{string.Concat(problems.Select(problem => $"\n- {problem}"))}");
        }

        var id = file.Id!;
        var failures = ConnectorFailurePolicy.Default;
        return new ConnectorDefinition(
            id,
            file.Type!,
            new Uri(file.Url!, UriKind.Absolute),
            TimeSpan.FromSeconds(file.TimeoutSeconds ?? DefaultTimeoutSeconds),
            file.MaxResultCharacters ?? DefaultMaxResultCharacters,
            new ConnectorSource(id, file.Source!.Label!.Trim(), file.Source.Description!.Trim(), file.Source.Examples ?? []),
            file.Instructions?.Trim() ?? string.Empty,
            file.Tools!.ToDictionary(
                tool => tool.Key,
                tool => new ConnectorToolSettings(
                    tool.Value?.Sha256,
                    tool.Value?.Chart is { } chart ? new ConnectorChartMapping(chart.Label!, chart.Value!, chart.Title) : null),
                StringComparer.Ordinal))
        {
            FailurePolicy = new ConnectorFailurePolicy(
                file.Retries ?? failures.Retries,
                file.FailuresBeforePause ?? failures.FailuresBeforePause,
                file.PauseSeconds is { } seconds ? TimeSpan.FromSeconds(seconds) : failures.Pause),
        };
    }

    private static void Check(FileContent file, List<string> problems)
    {
        if (!SourceId.IsValid(file.Id))
        {
            problems.Add("'id' must be 2 to 32 characters: lowercase letters, digits and '-', starting with a letter, and not 'auto'.");
        }

        if (file.Type != McpType)
        {
            problems.Add($"'type' must be '{McpType}'.");
        }

        if (!Uri.TryCreate(file.Url, UriKind.Absolute, out var url) || (url.Scheme != Uri.UriSchemeHttp && url.Scheme != Uri.UriSchemeHttps))
        {
            problems.Add("'url' must be an http or https address, such as http://localhost:5095/mcp.");
        }

        if (file.TimeoutSeconds is < MinTimeoutSeconds or > MaxTimeoutSeconds)
        {
            problems.Add($"'timeoutSeconds' must be {MinTimeoutSeconds} to {MaxTimeoutSeconds}.");
        }

        if (file.Retries is < 0 or > MaxRetries)
        {
            problems.Add($"'retries' must be 0 to {MaxRetries}.");
        }

        if (file.FailuresBeforePause is < 1 or > MaxFailuresBeforePause)
        {
            problems.Add($"'failuresBeforePause' must be 1 to {MaxFailuresBeforePause}.");
        }

        if (file.PauseSeconds is < 1 or > MaxPauseSeconds)
        {
            problems.Add($"'pauseSeconds' must be 1 to {MaxPauseSeconds}.");
        }

        if (file.MaxResultCharacters is < MinResultCharacters or > MaxResultCharacters)
        {
            problems.Add($"'maxResultCharacters' must be {MinResultCharacters} to {MaxResultCharacters}.");
        }

        if (string.IsNullOrWhiteSpace(file.Source?.Label))
        {
            problems.Add("'source.label' is required: the name shown with an answer, such as \"Gudang\".");
        }

        if (string.IsNullOrWhiteSpace(file.Source?.Description))
        {
            problems.Add("'source.description' is required: what the system knows, for choosing the answer source.");
        }

        if (file.Source?.Examples?.Any(string.IsNullOrWhiteSpace) == true)
        {
            problems.Add("'source.examples' must not hold an empty example.");
        }

        if (file.Tools is not { Count: > 0 })
        {
            problems.Add("'tools' must name at least one tool that may be used.");
            return;
        }

        foreach (var (name, tool) in file.Tools)
        {
            CheckTool(name, tool, problems);
        }
    }

    private static void CheckTool(string name, ToolContent? tool, List<string> problems)
    {
        if (string.IsNullOrWhiteSpace(name))
        {
            problems.Add("A tool in 'tools' has no name.");
        }

        if (tool?.Sha256 is { } sha256 && !Sha256Pattern().IsMatch(sha256))
        {
            problems.Add($"'tools.{name}.sha256' must be 64 lowercase hexadecimal characters, as GET /api/connectors shows it.");
        }

        if (tool?.Chart is { } chart)
        {
            if (string.IsNullOrWhiteSpace(chart.Label))
            {
                problems.Add($"'tools.{name}.chart.label' is required: the column that names each bar or slice.");
            }

            if (string.IsNullOrWhiteSpace(chart.Value))
            {
                problems.Add($"'tools.{name}.chart.value' is required: the column that holds each bar's or slice's number.");
            }
        }
    }

    [GeneratedRegex("^[0-9a-f]{64}$", RegexOptions.CultureInvariant)]
    private static partial Regex Sha256Pattern();

    // The file as written; every value is optional here, so the checks above can name what is missing.
    private sealed record FileContent(
        string? Id,
        string? Type,
        string? Url,
        int? TimeoutSeconds,
        int? Retries,
        int? FailuresBeforePause,
        int? PauseSeconds,
        int? MaxResultCharacters,
        SourceContent? Source,
        string? Instructions,
        Dictionary<string, ToolContent?>? Tools);

    private sealed record SourceContent(string? Label, string? Description, List<string>? Examples);

    private sealed record ToolContent(string? Sha256, ChartContent? Chart);

    private sealed record ChartContent(string? Label, string? Value, string? Title);
}
