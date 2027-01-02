using System.Text.RegularExpressions;
using PrivateAI.SharedKernel.Configuration;

namespace PrivateAI.Sources.Connectors;

/// <summary>
/// Reads the connector file of a system that speaks MCP strictly: an unknown field, a missing value or a value out of range stops the start, and
/// every problem of the file is named at once. A connector that is wrong would otherwise fail later, in a chat.
/// </summary>
public static partial class McpConnectorReader
{
    public const string McpType = "mcp";

    private const int DefaultMaxResultCharacters = 6000;
    private const int MinResultCharacters = 500;
    private const int MaxResultCharacters = 20_000;

    /// <exception cref="InvalidConfigurationException">The file cannot be used; the message says why, and on which line.</exception>
    public static McpConnectorDefinition Read(string fileName, string json)
    {
        var read = StrictJsonFile.Read<FileContent>(fileName, json);
        var file = read.Content;
        Check(file, read);
        read.ThrowIfRefused();

        var id = file.Id!;
        return new McpConnectorDefinition(
            id,
            new Uri(file.Url!, UriKind.Absolute),
            ConnectorFileChecks.Timeout(file),
            file.MaxResultCharacters ?? DefaultMaxResultCharacters,
            new ConnectorSource(id, file.Source!.Label!.Trim(), file.Source.Description!.Trim(), file.Source.Examples ?? [], file.Source.About?.Trim())
            {
                Words = new ConnectorQuestionWords(ConnectorFileChecks.DataWords(file.Source.DataWords))
                {
                    Everything = file.Source.Everything?.Trim(),
                    Fields = [.. (file.Words ?? []).Select(list => list.Value!.Label!)],
                },
            },
            file.Instructions?.Trim() ?? string.Empty,
            file.Tools!.ToDictionary(
                tool => tool.Key,
                tool => new ConnectorToolSettings(
                    tool.Value?.Sha256,
                    tool.Value?.Chart is { } chart ? ChartMapping(chart) : null)
                {
                    Words = ConnectorWordsReader.Words(tool.Value?.Words, file.Words),
                    Period = ConnectorWordsReader.Period(tool.Value?.Period),
                    Shown = ConnectorFileChecks.LookupTitle(tool.Value?.Shown),
                    Table = tool.Value?.Table is { } table ? [.. table.Select(column => new ConnectorTableColumn(column.Key.Trim(), column.Value!))] : [],
                },
                StringComparer.Ordinal))
        {
            FailurePolicy = ConnectorFileChecks.FailurePolicy(file),
            TestQuestions = ConnectorFileChecks.TestQuestions(file.TestQuestions),
            NotAvailable = ConnectorWordsReader.NotAvailable(file.NotAvailable),
        };
    }

    private static ConnectorChartMapping ChartMapping(ChartContent chart) => new(chart.Label!, chart.Value!, chart.Title)
    {
        Unit = chart.Unit?.Trim(),
        By = chart.By,
        Time = chart.Time is { } time ? [.. time.Select(value => value!)] : [],
        People = chart.People is { } people ? [.. people.Select(value => value!)] : [],
    };

    private static void Check(FileContent file, StrictJsonFile<FileContent> read)
    {
        ConnectorFileChecks.CheckConnection(file, McpType, "http://localhost:5095/mcp", read.Refuse);
        if (file.MaxResultCharacters is < MinResultCharacters or > MaxResultCharacters)
        {
            read.Refuse("maxResultCharacters", $"must be {MinResultCharacters} to {MaxResultCharacters}.");
        }

        ConnectorFileChecks.CheckSource(file.Source?.Label, file.Source?.About, file.Source?.Description, file.Source?.Examples, file.Source?.DataWords, file.Source?.Everything, read.Refuse);
        ConnectorWordsReader.CheckLists(file.Words, read);
        ConnectorWordsReader.CheckNotAvailable(file.NotAvailable, file.Words, read);
        if (file.Tools is not { Count: > 0 })
        {
            read.Refuse("tools", "must name at least one tool that may be used.");
            return;
        }

        foreach (var (name, tool) in file.Tools)
        {
            CheckTool(name, tool, file.Words, read);
            ConnectorWordsReader.CheckTool(name, tool?.Words, tool?.Period, file.Words, read);
        }

        ConnectorFileChecks.CheckTestQuestions(file.TestQuestions, file.Tools.Keys, read.Refuse);
    }

    private static void CheckTool(string name, ToolContent? tool, Dictionary<string, WordListContent?>? lists, StrictJsonFile<FileContent> read)
    {
        if (string.IsNullOrWhiteSpace(name))
        {
            read.Refuse("tools", "has a tool without a name.");
        }

        if (tool?.Sha256 is { } sha256 && !Sha256Pattern().IsMatch(sha256))
        {
            read.Refuse($"tools.{name}.sha256", "must be 64 lowercase hexadecimal characters, as GET /api/connectors shows it.");
        }

        ConnectorFileChecks.CheckLookupTitle($"tools.{name}.shown", tool?.Shown, read.Refuse);
        ConnectorFileChecks.CheckTable($"tools.{name}.table", tool?.Table, read.Refuse);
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

            if (chart.Unit is not null && string.IsNullOrWhiteSpace(chart.Unit))
            {
                read.Refuse($"tools.{name}.chart.unit", "must not be empty. Leave it out when the title says what the numbers are.");
            }

            if (chart.By is not null && tool.Words?.ContainsKey(chart.By) != true)
            {
                read.Refuse($"tools.{name}.chart.by", "must be an argument of 'words': its values are named in the title of the chart.");
            }

            CheckValues("time", chart.Time, "those that are about time, such as \"month\"");
            CheckValues("people", chart.People, "those that are about people, such as \"technician\"");

            void CheckValues(string key, List<string?>? values, string which)
            {
                if (values?.Exists(value => value is null || ValuesOf(chart.By)?.ContainsKey(value) != true) == true)
                {
                    read.Refuse($"tools.{name}.chart.{key}", $"must name values of the list that 'chart.by' is read with, {which}.");
                }
            }
        }

        // The values of the list an argument is read with.
        Dictionary<string, List<string?>?>? ValuesOf(string? argument) =>
            argument is not null && tool.Words?.GetValueOrDefault(argument) is { } list ? lists?.GetValueOrDefault(list)?.Values : null;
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
        List<TestQuestionContent?>? TestQuestions) : IConnectorFileContent;

    private sealed record SourceContent(
        string? Label, string? About, string? Description, List<string>? Examples, List<string?>? DataWords, string? Everything);

    private sealed record ToolContent(
        string? Sha256, ShownContent? Shown, ChartContent? Chart, Dictionary<string, string?>? Words, PeriodContent? Period, OrderedDictionary<string, string?>? Table);

    private sealed record ChartContent(string? Label, string? Value, string? Title, string? Unit, string? By, List<string?>? Time, List<string?>? People);
}
