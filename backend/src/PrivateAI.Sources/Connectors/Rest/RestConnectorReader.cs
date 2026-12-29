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
    private const int MaxOrder = 99;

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
        RestDataReader.Check(file.Data, RestPeriodReader.UsedLists(file.Catalog), read.Refuse);
        RestCatalogReader.Check(file.Catalog, file.Data, read.Refuse);
        var texts = new RestTextsReader(promptFile, read.Refuse);
        texts.Check(file.Tools, file.Texts, chartsAreSplit: file.Catalog?.Charts?.SplitBy is not null);
        ConnectorFileChecks.CheckTestQuestions(file.TestQuestions, RestTextsReader.ToolNames(file.Tools), read.Refuse);
        read.ThrowIfRefused();

        var catalog = RestCatalogReader.Build(file.Catalog!, file.Data!);
        var said = texts.Texts(file.Texts!);
        return new RestConnectorDefinition(
            file.Id!,
            new Uri(file.Url!, UriKind.Absolute),
            ConnectorFileChecks.Timeout(file),
            file.Auth?.Header,
            Source(file.Id!, file.Source!) with { Words = QuestionWords(file.Source!, catalog, said) },
            file.Data!.ToDictionary(data => data.Key, data => RestDataReader.Build(data.Value!), StringComparer.Ordinal),
            catalog,
            texts.Tools(file.Tools!),
            said)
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
        ConnectorFileChecks.CheckSource(source?.Label, source?.About, source?.Description, source?.Examples, source?.DataWords, source?.Everything, refuse);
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

        if (source.DataName is not null && string.IsNullOrWhiteSpace(source.DataName))
        {
            refuse("source.dataName", "must not be empty. Leave it out to not name this data in the rules of other sources.");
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

    private static ConnectorSource Source(string id, RestSourceContent source)
    {
        var label = source.Label!.Trim();
        return new ConnectorSource(id, label, source.Description!.Trim(), [.. (source.Examples ?? []).OfType<string>()], source.About?.Trim())
        {
            System = source.System?.Trim() ?? label,
            Name = source.Name ?? id,
            Order = source.Order ?? ConnectorSource.DefaultOrder,
            DataName = source.DataName?.Trim(),
            Rules = Lines(source.Rules),
            ExampleLines = Lines(source.ExampleLines),
            Capability = source.Capability is { } said ? new SourceCapability(said.Order!.Value, said.Text!.Trim(), said.Charts?.Trim()) : null,
        };
    }

    /// <summary>The rest of what tells a follow-up from a new question is in the file already: its fields, and the period it needs.</summary>
    private static ConnectorQuestionWords QuestionWords(RestSourceContent source, RestCatalog catalog, RestTexts texts) =>
        new(ConnectorFileChecks.DataWords(source.DataWords))
        {
            Everything = source.Everything?.Trim(),
            Fields = [.. catalog.Fields.SelectMany(field => field.Words.Prepend(field.Label)).Distinct(StringComparer.OrdinalIgnoreCase)],
            AboutEveryone = texts.FollowUp.AboutEveryone?.Words ?? [],
            NeedsPeriod = catalog.Period is not null,
            LooksAhead = RestFollowUpCheck.LooksAhead(catalog),
        };

    private static IReadOnlyList<PickerLine> Lines(List<PickerLineContent?>? lines) =>
        [.. (lines ?? []).Select(line => new PickerLine(line!.Order!.Value, line.Text!.Trim(), RestTextsReader.Sources(line.OnlyWith)))];

    [GeneratedRegex(@"\A[A-Za-z0-9!#$%&'*+.^_`|~-]+\z", RegexOptions.CultureInvariant)]
    private static partial Regex HeaderName();
}
