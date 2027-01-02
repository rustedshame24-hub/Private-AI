using PrivateAI.SharedKernel.Chat;
using PrivateAI.Sources.Connectors.Rest;

namespace PrivateAI.Sources.Connectors;

/// <summary>
/// What the files of every type of connector have in common: how the system is reached, what happens when it cannot be,
/// and which source it is. <c>refuse</c> notes a problem under the field's path.
/// </summary>
internal static class ConnectorFileChecks
{
    private const int DefaultTimeoutSeconds = 10;
    private const int MinTimeoutSeconds = 1;
    private const int MaxTimeoutSeconds = 120;
    private const int MaxRetries = 3;
    private const int MaxFailuresBeforePause = 20;
    private const int MaxPauseSeconds = 3600;

    public static void CheckConnection(IConnectorFileContent file, string type, string exampleUrl, Action<string, string> refuse)
    {
        if (!SourceId.IsValid(file.Id))
        {
            refuse("id", "must be 2 to 32 characters: lowercase letters, digits and '-', starting with a letter, and not 'auto'.");
        }

        if (file.Type != type)
        {
            refuse("type", $"must be '{McpConnectorReader.McpType}' or '{RestConnectorReader.RestType}'.");
        }

        if (!Uri.TryCreate(file.Url, UriKind.Absolute, out var url) || (url.Scheme != Uri.UriSchemeHttp && url.Scheme != Uri.UriSchemeHttps))
        {
            refuse("url", $"must be an http or https address, such as {exampleUrl}.");
        }

        if (file.TimeoutSeconds is < MinTimeoutSeconds or > MaxTimeoutSeconds)
        {
            refuse("timeoutSeconds", $"must be {MinTimeoutSeconds} to {MaxTimeoutSeconds}.");
        }

        if (file.Retries is < 0 or > MaxRetries)
        {
            refuse("retries", $"must be 0 to {MaxRetries}.");
        }

        if (file.FailuresBeforePause is < 1 or > MaxFailuresBeforePause)
        {
            refuse("failuresBeforePause", $"must be 1 to {MaxFailuresBeforePause}.");
        }

        if (file.PauseSeconds is < 1 or > MaxPauseSeconds)
        {
            refuse("pauseSeconds", $"must be 1 to {MaxPauseSeconds}.");
        }
    }

    /// <param name="path">Where it is in the file: "tools.list.shown".</param>
    public static void CheckLookupTitle(string path, ShownContent? shown, Action<string, string> refuse)
    {
        if (shown is null)
        {
            return;
        }

        if (string.IsNullOrWhiteSpace(shown.Title))
        {
            refuse($"{path}.title", "is required: what was looked up, for the user, such as \"Daftar pesanan\".");
        }

        foreach (var (key, text) in new[] { ("all", shown.All), ("counts", shown.Counts) })
        {
            if (text is not null && string.IsNullOrWhiteSpace(text))
            {
                refuse($"{path}.{key}", "must not be empty. Leave it out to use the usual words.");
            }
        }
    }

    /// <summary>The columns of a table: by what the user reads above each, where its values are.</summary>
    public static void CheckTable(string path, OrderedDictionary<string, string?>? table, Action<string, string> refuse)
    {
        if (table is null)
        {
            return;
        }

        if (table.Count == 0)
        {
            refuse(path, "must name at least one column. Leave it out to show every column by its own name.");
        }

        if (table.Any(column => string.IsNullOrWhiteSpace(column.Key) || string.IsNullOrWhiteSpace(column.Value)))
        {
            refuse(path, "has a column without a title or a value, such as \"Nama\": \"nama\".");
        }
    }

    public static ConnectorLookupTitle? LookupTitle(ShownContent? shown) =>
        shown is null ? null : new ConnectorLookupTitle(shown.Title!.Trim(), shown.All?.Trim(), shown.Counts?.Trim());

    public static void CheckSource(
        string? label, string? about, string? description, IReadOnlyList<string?>? examples, IReadOnlyList<string?>? dataWords, string? everything, Action<string, string> refuse)
    {
        if (string.IsNullOrWhiteSpace(label))
        {
            refuse("source.label", "is required: the name shown with an answer, such as \"Gudang\".");
        }

        if (string.IsNullOrWhiteSpace(description))
        {
            refuse("source.description", "is required: what the system knows, for choosing the answer source.");
        }

        if (about is not null && string.IsNullOrWhiteSpace(about))
        {
            refuse("source.about", "must not be empty. Leave it out to keep the system off the start page.");
        }

        if (examples?.Any(string.IsNullOrWhiteSpace) == true)
        {
            refuse("source.examples", "must not hold an empty example.");
        }

        if (dataWords?.Any(string.IsNullOrWhiteSpace) == true)
        {
            refuse("source.dataWords", "must not hold an empty word.");
        }

        if (everything is not null && string.IsNullOrWhiteSpace(everything))
        {
            refuse("source.everything", "must not be empty. Leave it out to use the word of the user's question, as in \"semua barang\".");
        }
    }

    /// <param name="tools">The tools the file names, for a question that expects another one.</param>
    public static void CheckTestQuestions(
        IReadOnlyList<TestQuestionContent?>? questions, IReadOnlyCollection<string> tools, Action<string, string> refuse)
    {
        const string Field = "testQuestions";
        foreach (var test in questions ?? [])
        {
            if (string.IsNullOrWhiteSpace(test?.Question))
            {
                refuse(Field, "has a question without text.");
                continue;
            }

            if (test.Tool is null || !tools.Contains(test.Tool))
            {
                refuse(Field, $"names the tool '{test.Tool}' for \"{test.Question}\", which is not one of 'tools'.");
            }

            foreach (var (name, _) in (test.Arguments ?? []).Where(argument => string.IsNullOrWhiteSpace(argument.Value)))
            {
                refuse(Field, $"has no value for '{name}' of \"{test.Question}\". Leave out what the model must not fill in.");
            }
        }
    }

    /// <summary>What the users call the data; every word of a checked file is there.</summary>
    public static IReadOnlyList<string> DataWords(IReadOnlyList<string?>? words) => [.. (words ?? []).Select(word => word!.Trim())];

    public static TimeSpan Timeout(IConnectorFileContent file) => TimeSpan.FromSeconds(file.TimeoutSeconds ?? DefaultTimeoutSeconds);

    public static ConnectorFailurePolicy FailurePolicy(IConnectorFileContent file)
    {
        var without = ConnectorFailurePolicy.Default;
        return new ConnectorFailurePolicy(
            file.Retries ?? without.Retries,
            file.FailuresBeforePause ?? without.FailuresBeforePause,
            file.PauseSeconds is { } seconds ? TimeSpan.FromSeconds(seconds) : without.Pause);
    }

    public static IReadOnlyList<ConnectorTestQuestion> TestQuestions(IReadOnlyList<TestQuestionContent?>? questions) =>
    [
        .. (questions ?? []).Select(test => new ConnectorTestQuestion(
            test!.Question!.Trim(),
            test.Tool!,
            (test.Arguments ?? []).ToDictionary(argument => argument.Key, argument => argument.Value!, StringComparer.Ordinal))),
    ];
}

/// <summary>How a connector file of any type says where the system is and what happens when it cannot be reached.</summary>
internal interface IConnectorFileContent
{
    string? Id { get; }

    string? Type { get; }

    string? Url { get; }

    int? TimeoutSeconds { get; }

    int? Retries { get; }

    int? FailuresBeforePause { get; }

    int? PauseSeconds { get; }
}

/// <summary>How what a tool looked up is called for the user, as written in the file.</summary>
internal sealed record ShownContent(string? Title, string? All, string? Counts);

/// <summary>A test question as written in the file.</summary>
internal sealed record TestQuestionContent(string? Question, string? Tool, Dictionary<string, string?>? Arguments);
