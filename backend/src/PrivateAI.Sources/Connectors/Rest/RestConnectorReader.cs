using System.Text.RegularExpressions;
using PrivateAI.SharedKernel.Chat;
using PrivateAI.SharedKernel.Configuration;

namespace PrivateAI.Sources.Connectors.Rest;

/// <summary>
/// Reads the connector file of a system with a REST API as strictly as <see cref="McpConnectorReader"/> reads the
/// other type: every mistake in the file, and in the prompt files it names, is reported at once and stops the start.
/// </summary>
public static partial class RestConnectorReader
{
    public const string RestType = "rest";

    private const string ApiKeyType = "apiKey";
    private const string TextType = "text";
    private const string DateType = "date";
    private const int MaxOrder = 99;
    private const int MaxRowsPerPage = 10_000;

    /// <param name="promptFile">The text of a file of the customer folder, by its path in it; <c>null</c> when it is not there.</param>
    /// <exception cref="InvalidConfigurationException">The file cannot be used; the message says why, and on which line.</exception>
    public static RestConnectorDefinition Read(string fileName, string json, Func<string, string?> promptFile)
    {
        ArgumentNullException.ThrowIfNull(promptFile);

        var read = StrictJsonFile.Read<RestFileContent>(fileName, json);
        var file = read.Content;
        ConnectorFileChecks.CheckConnection(file, RestType, "http://localhost:5090/", read.Refuse);
        CheckAuth(file.Auth, read.Refuse);
        CheckSource(file.Source, read.Refuse);
        CheckData(file, read.Refuse);
        RestCatalogReader.Check(file.Catalog, file.Data, read.Refuse);
        var texts = new RestTextsReader(promptFile, read.Refuse);
        texts.Check(file.Tools, file.Texts);
        ConnectorFileChecks.CheckTestQuestions(file.TestQuestions, RestTextsReader.ToolNames(file.Tools), read.Refuse);
        read.ThrowIfRefused();

        return new RestConnectorDefinition(
            file.Id!,
            new Uri(file.Url!, UriKind.Absolute),
            ConnectorFileChecks.Timeout(file),
            file.Auth?.Header,
            Source(file.Id!, file.Source!),
            file.Data!.ToDictionary(data => data.Key, data => Data(data.Value!), StringComparer.Ordinal),
            RestCatalogReader.Build(file.Catalog!),
            texts.Tools(file.Tools!),
            texts.Texts(file.Texts!))
        {
            FailurePolicy = ConnectorFileChecks.FailurePolicy(file),
            TestQuestions = ConnectorFileChecks.TestQuestions(file.TestQuestions),
        };
    }

    private static void CheckAuth(AuthContent? auth, Action<string, string> refuse)
    {
        if (auth is null)
        {
            return;
        }

        if (auth.Type != ApiKeyType)
        {
            refuse("auth.type", $"must be '{ApiKeyType}'.");
        }

        if (auth.Header is null || !HeaderName().IsMatch(auth.Header))
        {
            refuse("auth.header", "must be the name of the request header that carries the key, such as \"X-Api-Key\". The key itself is never in this file.");
        }
    }

    private static void CheckSource(RestSourceContent? source, Action<string, string> refuse)
    {
        ConnectorFileChecks.CheckSource(source?.Label, source?.About, source?.Description, source?.Examples, refuse);
        if (source is null)
        {
            return;
        }

        if (source.System is not null && string.IsNullOrWhiteSpace(source.System))
        {
            refuse("source.system", "must not be empty. Leave it out to show the label.");
        }

        if (source.Name is not null && !SourceId.IsValid(source.Name))
        {
            refuse("source.name", "must be one short lowercase word: the model replies with it to choose this source.");
        }

        CheckOrder("source.order", source.Order, isRequired: false, refuse);
        CheckLines("source.rules", source.Rules, refuse);
        CheckLines("source.exampleLines", source.ExampleLines, refuse);
        if (source.Capability is { } capability)
        {
            CheckOrder("source.capability.order", capability.Order, isRequired: true, refuse);
            if (string.IsNullOrWhiteSpace(capability.Text))
            {
                refuse("source.capability.text", "is required: what can be asked, as plain chat lists it.");
            }
        }
    }

    private static void CheckLines(string field, List<PickerLineContent?>? lines, Action<string, string> refuse)
    {
        foreach (var line in lines ?? [])
        {
            CheckOrder(field, line?.Order, isRequired: true, refuse);
            if (string.IsNullOrWhiteSpace(line?.Text))
            {
                refuse(field, "has a line without 'text'.");
            }

            RestTextsReader.CheckSources(field, "onlyWith", line?.OnlyWith, refuse);
        }
    }

    private static void CheckOrder(string field, int? order, bool isRequired, Action<string, string> refuse)
    {
        if (order is < 1 or > MaxOrder || (isRequired && order is null))
        {
            refuse(field, $"needs an 'order' of 1 to {MaxOrder}: where the line goes among those of all sources, lowest first.");
        }
    }

    private static void CheckData(RestFileContent file, Action<string, string> refuse)
    {
        if (file.Data is not { Count: > 0 })
        {
            refuse("data", "must name at least one list of the system.");
            return;
        }

        foreach (var (name, data) in file.Data)
        {
            CheckData($"data.{name}", data, refuse);
            if (file.Catalog?.Data is { } used && used != name)
            {
                refuse($"data.{name}", "is not used by 'catalog'.");
            }
        }
    }

    private static void CheckData(string field, DataContent? data, Action<string, string> refuse)
    {
        if (data?.Path is null || !DataPath().IsMatch(data.Path))
        {
            refuse($"{field}.path", "must be a path below 'url', such as \"api/barang\", without parameters.");
        }

        if (data?.Rows is not null && string.IsNullOrWhiteSpace(data.Rows))
        {
            refuse($"{field}.rows", "must name the property that holds the list. Leave it out when the answer is the list itself.");
        }

        if (data?.Paging is { } paging)
        {
            CheckPaging($"{field}.paging", paging, refuse);
        }

        if (data?.Columns is not { Count: > 0 } columns)
        {
            refuse($"{field}.columns", $"must name at least one column, each with its type: '{TextType}' or '{DateType}'.");
            return;
        }

        foreach (var (column, type) in columns)
        {
            if (!ColumnName().IsMatch(column))
            {
                refuse($"{field}.columns.{column}", "must be a name of letters, digits and '_', starting with a letter, as the system's JSON has it.");
            }

            if (type is not (TextType or DateType))
            {
                refuse($"{field}.columns.{column}", $"must be '{TextType}' or '{DateType}'.");
            }
        }

        foreach (var column in (data.Required ?? []).Where(column => column is null || !columns.ContainsKey(column)))
        {
            refuse($"{field}.required", $"names '{column}', which is not one of 'columns'.");
        }
    }

    private static void CheckPaging(string field, PagingContent paging, Action<string, string> refuse)
    {
        if (paging.PageParameter is null || !ColumnName().IsMatch(paging.PageParameter))
        {
            refuse($"{field}.pageParameter", "is required: the parameter that takes the page's number.");
        }

        if (paging.SizeParameter is null || !ColumnName().IsMatch(paging.SizeParameter) || paging.SizeParameter == paging.PageParameter)
        {
            refuse($"{field}.sizeParameter", "is required: the parameter that takes how many rows a page has, another one than 'pageParameter'.");
        }

        if (paging.RowsPerPage is null or < 1 or > MaxRowsPerPage)
        {
            refuse($"{field}.rowsPerPage", $"must be 1 to {MaxRowsPerPage}: how many rows to ask for at a time.");
        }
    }

    private static ConnectorSource Source(string id, RestSourceContent source)
    {
        var label = source.Label!.Trim();
        return new ConnectorSource(id, label, source.Description!.Trim(), [.. (source.Examples ?? []).OfType<string>()], source.About?.Trim())
        {
            System = source.System?.Trim() ?? label,
            Name = source.Name ?? id,
            Order = source.Order ?? ConnectorSource.DefaultOrder,
            Rules = Lines(source.Rules),
            ExampleLines = Lines(source.ExampleLines),
            Capability = source.Capability is { } said ? new SourceCapability(said.Order!.Value, said.Text!.Trim(), said.Charts?.Trim()) : null,
        };
    }

    private static IReadOnlyList<PickerLine> Lines(List<PickerLineContent?>? lines) =>
        [.. (lines ?? []).Select(line => new PickerLine(line!.Order!.Value, line.Text!.Trim(), RestTextsReader.Sources(line.OnlyWith)))];

    private static RestData Data(DataContent data) => new(
        data.Path!,
        data.Rows?.Trim(),
        data.Paging is { } paging ? new RestPaging(paging.PageParameter!, paging.SizeParameter!, paging.RowsPerPage!.Value) : null,
        [
            .. data.Columns!.Select(column => new RestColumn(
                column.Key,
                column.Value == DateType ? RestColumnType.Date : RestColumnType.Text,
                IsRequired: data.Required?.Contains(column.Key) == true)),
        ]);

    /// <summary>Whether a column of the file holds dates; its type was checked with the data.</summary>
    internal static bool IsDate(string? type) => type == DateType;

    [GeneratedRegex(@"\A[A-Za-z0-9!#$%&'*+.^_`|~-]+\z", RegexOptions.CultureInvariant)]
    private static partial Regex HeaderName();

    // Segments of ordinary characters: no scheme, no "..", no parameters, so a path never leaves the system's address.
    [GeneratedRegex(@"\A[A-Za-z0-9_-]+(?:\.[A-Za-z0-9_-]+)*(?:/[A-Za-z0-9_-]+(?:\.[A-Za-z0-9_-]+)*)*\z", RegexOptions.CultureInvariant)]
    private static partial Regex DataPath();

    [GeneratedRegex(@"\A[A-Za-z][A-Za-z0-9_]*\z", RegexOptions.CultureInvariant)]
    private static partial Regex ColumnName();
}
