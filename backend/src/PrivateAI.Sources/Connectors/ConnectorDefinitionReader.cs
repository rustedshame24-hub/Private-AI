using System.Text.RegularExpressions;
using PrivateAI.SharedKernel.Chat;
using PrivateAI.SharedKernel.Configuration;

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

    /// <exception cref="InvalidConfigurationException">The file cannot be used; the message says why, and on which line.</exception>
    public static ConnectorDefinition Read(string fileName, string json)
    {
        var read = StrictJsonFile.Read<FileContent>(fileName, json);
        var file = read.Content;
        Check(file, read);
        read.ThrowIfRefused();

        var id = file.Id!;
        var failures = ConnectorFailurePolicy.Default;
        return new ConnectorDefinition(
            id,
            file.Type!,
            new Uri(file.Url!, UriKind.Absolute),
            TimeSpan.FromSeconds(file.TimeoutSeconds ?? DefaultTimeoutSeconds),
            file.MaxResultCharacters ?? DefaultMaxResultCharacters,
            new ConnectorSource(id, file.Source!.Label!.Trim(), file.Source.Description!.Trim(), file.Source.Examples ?? [], file.Source.About?.Trim()),
            file.Instructions?.Trim() ?? string.Empty,
            file.Tools!.ToDictionary(
                tool => tool.Key,
                tool => new ConnectorToolSettings(
                    tool.Value?.Sha256,
                    tool.Value?.Chart is { } chart ? new ConnectorChartMapping(chart.Label!, chart.Value!, chart.Title) : null)
                {
                    Words = ConnectorWordsReader.Words(tool.Value?.Words, file.Words),
                    Period = ConnectorWordsReader.Period(tool.Value?.Period),
                },
                StringComparer.Ordinal))
        {
            FailurePolicy = new ConnectorFailurePolicy(
                file.Retries ?? failures.Retries,
                file.FailuresBeforePause ?? failures.FailuresBeforePause,
                file.PauseSeconds is { } seconds ? TimeSpan.FromSeconds(seconds) : failures.Pause),
            TestQuestions =
            [
                .. (file.TestQuestions ?? []).Select(test => new ConnectorTestQuestion(
                    test!.Question!.Trim(),
                    test.Tool!,
                    (test.Arguments ?? []).ToDictionary(argument => argument.Key, argument => argument.Value!, StringComparer.Ordinal))),
            ],
            NotAvailable = ConnectorWordsReader.NotAvailable(file.NotAvailable),
        };
    }

    private static void Check(FileContent file, StrictJsonFile<FileContent> read)
    {
        if (!SourceId.IsValid(file.Id))
        {
            read.Refuse("id", "must be 2 to 32 characters: lowercase letters, digits and '-', starting with a letter, and not 'auto'.");
        }

        if (file.Type != McpType)
        {
            read.Refuse("type", $"must be '{McpType}'.");
        }

        if (!Uri.TryCreate(file.Url, UriKind.Absolute, out var url) || (url.Scheme != Uri.UriSchemeHttp && url.Scheme != Uri.UriSchemeHttps))
        {
            read.Refuse("url", "must be an http or https address, such as http://localhost:5095/mcp.");
        }

        if (file.TimeoutSeconds is < MinTimeoutSeconds or > MaxTimeoutSeconds)
        {
            read.Refuse("timeoutSeconds", $"must be {MinTimeoutSeconds} to {MaxTimeoutSeconds}.");
        }

        if (file.Retries is < 0 or > MaxRetries)
        {
            read.Refuse("retries", $"must be 0 to {MaxRetries}.");
        }

        if (file.FailuresBeforePause is < 1 or > MaxFailuresBeforePause)
        {
            read.Refuse("failuresBeforePause", $"must be 1 to {MaxFailuresBeforePause}.");
        }

        if (file.PauseSeconds is < 1 or > MaxPauseSeconds)
        {
            read.Refuse("pauseSeconds", $"must be 1 to {MaxPauseSeconds}.");
        }

        if (file.MaxResultCharacters is < MinResultCharacters or > MaxResultCharacters)
        {
            read.Refuse("maxResultCharacters", $"must be {MinResultCharacters} to {MaxResultCharacters}.");
        }

        if (string.IsNullOrWhiteSpace(file.Source?.Label))
        {
            read.Refuse("source.label", "is required: the name shown with an answer, such as \"Gudang\".");
        }

        if (string.IsNullOrWhiteSpace(file.Source?.Description))
        {
            read.Refuse("source.description", "is required: what the system knows, for choosing the answer source.");
        }

        if (file.Source?.About is { } about && string.IsNullOrWhiteSpace(about))
        {
            read.Refuse("source.about", "must not be empty. Leave it out to keep the system off the start page.");
        }

        if (file.Source?.Examples?.Any(string.IsNullOrWhiteSpace) == true)
        {
            read.Refuse("source.examples", "must not hold an empty example.");
        }

        ConnectorWordsReader.CheckLists(file.Words, read);
        ConnectorWordsReader.CheckNotAvailable(file.NotAvailable, file.Words, read);
        if (file.Tools is not { Count: > 0 })
        {
            read.Refuse("tools", "must name at least one tool that may be used.");
            return;
        }

        foreach (var (name, tool) in file.Tools)
        {
            CheckTool(name, tool, read);
            ConnectorWordsReader.CheckTool(name, tool?.Words, tool?.Period, file.Words, read);
        }

        foreach (var test in file.TestQuestions ?? [])
        {
            CheckTestQuestion(test, file.Tools, read);
        }
    }

    private static void CheckTool(string name, ToolContent? tool, StrictJsonFile<FileContent> read)
    {
        if (string.IsNullOrWhiteSpace(name))
        {
            read.Refuse("tools", "has a tool without a name.");
        }

        if (tool?.Sha256 is { } sha256 && !Sha256Pattern().IsMatch(sha256))
        {
            read.Refuse($"tools.{name}.sha256", "must be 64 lowercase hexadecimal characters, as GET /api/connectors shows it.");
        }

        if (tool?.Chart is { } chart)
        {
            if (string.IsNullOrWhiteSpace(chart.Label))
            {
                read.Refuse($"tools.{name}.chart.label", "is required: the column that names each bar or slice.");
            }

            if (string.IsNullOrWhiteSpace(chart.Value))
            {
                read.Refuse($"tools.{name}.chart.value", "is required: the column that holds each bar's or slice's number.");
            }
        }
    }

    private static void CheckTestQuestion(
        TestQuestionContent? test, Dictionary<string, ToolContent?> tools, StrictJsonFile<FileContent> read)
    {
        const string Field = "testQuestions";
        if (string.IsNullOrWhiteSpace(test?.Question))
        {
            read.Refuse(Field, "has a question without text.");
            return;
        }

        if (test.Tool is null || !tools.ContainsKey(test.Tool))
        {
            read.Refuse(Field, $"names the tool '{test.Tool}' for \"{test.Question}\", which is not one of 'tools'.");
        }

        foreach (var (name, _) in (test.Arguments ?? []).Where(argument => string.IsNullOrWhiteSpace(argument.Value)))
        {
            read.Refuse(Field, $"has no value for '{name}' of \"{test.Question}\". Leave out what the model must not fill in.");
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
        List<string?>? NotAvailable,
        Dictionary<string, WordListContent?>? Words,
        Dictionary<string, ToolContent?>? Tools,
        List<TestQuestionContent?>? TestQuestions);

    private sealed record SourceContent(string? Label, string? About, string? Description, List<string>? Examples);

    private sealed record ToolContent(string? Sha256, ChartContent? Chart, Dictionary<string, string?>? Words, PeriodContent? Period);

    private sealed record ChartContent(string? Label, string? Value, string? Title);

    private sealed record TestQuestionContent(string? Question, string? Tool, Dictionary<string, string?>? Arguments);
}
