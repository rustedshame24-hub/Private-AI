namespace PrivateAI.Sources.Connectors;

/// <summary>One system as its connector file describes it. The token is not part of it: it lives in secrets.</summary>
/// <param name="Id">Short lowercase name, unique among connectors, such as "gudang".</param>
/// <param name="Type">The protocol; only "mcp" for now.</param>
/// <param name="Url">The system's address; the configuration may override the file's (<c>Connectors:{id}:Url</c>).</param>
/// <param name="Timeout">How long one call may take before the system counts as not answering.</param>
/// <param name="MaxResultCharacters">Longest tool result given to the model; a longer one is cut and says so.</param>
/// <param name="Source">The answer source the system is, for the picker and the UI.</param>
/// <param name="Instructions">Added to the model's instructions when it chooses a tool, such as how values are written.</param>
/// <param name="Tools">The tools that may be used, by name; the system's other tools are never offered.</param>
public sealed record ConnectorDefinition(
    string Id,
    string Type,
    Uri Url,
    TimeSpan Timeout,
    int MaxResultCharacters,
    ConnectorSource Source,
    string Instructions,
    IReadOnlyDictionary<string, ConnectorToolSettings> Tools)
{
    /// <summary>What happens when the system cannot be asked.</summary>
    public ConnectorFailurePolicy FailurePolicy { get; init; } = ConnectorFailurePolicy.Default;

    /// <summary>What the model is asked when the connector is checked.</summary>
    public IReadOnlyList<ConnectorTestQuestion> TestQuestions { get; init; } = [];

    /// <summary>
    /// What the system does not keep, in the users' words, such as "harga". A question that names one is not looked up,
    /// whatever tool the model picks: the numbers of another tool would be taken for it.
    /// </summary>
    public IReadOnlyList<string> NotAvailable { get; init; } = [];
}

/// <summary>What the connector file says about one tool.</summary>
/// <param name="Sha256">
/// The fingerprint its definition must have (<see cref="ToolDefinitionHash"/>); <c>null</c> while it is not pinned
/// yet, and then the tool is not offered.
/// </param>
/// <param name="Chart">How its structured rows become a chart; <c>null</c> when it draws none.</param>
public sealed record ConnectorToolSettings(string? Sha256, ConnectorChartMapping? Chart)
{
    public static readonly IReadOnlyDictionary<string, ConnectorWordList> NoWords = new Dictionary<string, ConnectorWordList>();

    /// <summary>By argument, what the users call its values; an argument that is not here is passed on as the model wrote it.</summary>
    public IReadOnlyDictionary<string, ConnectorWordList> Words { get; init; } = NoWords;

    /// <summary>The arguments that are the days of a period; <c>null</c> when the tool takes none.</summary>
    public ConnectorPeriod? Period { get; init; }
}

/// <summary>How a tool's structured rows become a chart: which column names the bars or slices and which holds their value.</summary>
/// <param name="Title">The chart's title; the value column's name when <c>null</c>.</param>
public sealed record ConnectorChartMapping(string Label, string Value, string? Title);
