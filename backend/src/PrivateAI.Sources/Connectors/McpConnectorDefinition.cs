namespace PrivateAI.Sources.Connectors;

/// <summary>A system that speaks MCP, and so brings its own tools; the file says which of them may be used, and how.</summary>
/// <param name="MaxResultCharacters">Longest tool result given to the model; a longer one is cut and says so.</param>
/// <param name="Instructions">Added to the model's instructions when it chooses a tool, such as how values are written.</param>
/// <param name="Tools">The tools that may be used, by name; the system's other tools are never offered.</param>
public sealed record McpConnectorDefinition(
    string Id,
    Uri Url,
    TimeSpan Timeout,
    int MaxResultCharacters,
    ConnectorSource Source,
    string Instructions,
    IReadOnlyDictionary<string, ConnectorToolSettings> Tools) : ConnectorDefinition(Id, Url, Timeout, Source)
{
    public override string Type => McpConnectorReader.McpType;

    public override bool NeedsToken => true;

    /// <summary>
    /// What the system does not keep, in the users' words, such as "harga". A question that names one is not looked up,
    /// whatever tool the model picks: the numbers of another tool would be taken for it.
    /// </summary>
    public IReadOnlyList<string> NotAvailable { get; init; } = [];

    public override bool AsksFor(string tool) => Tools.ContainsKey(tool);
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

    /// <summary>How what it looked up is called for the user; <c>null</c> to show the tool's own name.</summary>
    public ConnectorLookupTitle? Shown { get; init; }

    /// <summary>The columns of its rows the user is shown; empty to show every column by its own name.</summary>
    public IReadOnlyList<ConnectorTableColumn> Table { get; init; } = [];
}

/// <param name="Title">What the user reads above it: "Nomor".</param>
/// <param name="Column">The property of a row: "number".</param>
public sealed record ConnectorTableColumn(string Title, string Column);

/// <summary>How what a tool looked up is called for the user.</summary>
/// <param name="Title">What was looked up: "Daftar pesanan".</param>
/// <param name="All">The same when nothing was narrowed: "Semua pesanan"; <c>null</c> for the title.</param>
/// <param name="Counts">What its records are called: "pesanan"; <c>null</c> for the usual word.</param>
public sealed record ConnectorLookupTitle(string Title, string? All, string? Counts);

/// <summary>How a tool's structured rows become a chart: which column names the bars or slices and which holds their value.</summary>
/// <param name="Title">The chart's title; the value column's name when <c>null</c>.</param>
public sealed record ConnectorChartMapping(string Label, string Value, string? Title)
{
    /// <summary>What the values are, such as "menit"; <c>null</c> when the title says it.</summary>
    public string? Unit { get; init; }

    /// <summary>The argument that says what the rows are per; <c>null</c> when they are always per the same.</summary>
    public string? By { get; init; }

    /// <summary>The values of <see cref="By"/> that are about time, such as "month": only along those a line can be drawn.</summary>
    public IReadOnlyList<string> Time { get; init; } = [];

    /// <summary>The values of <see cref="By"/> that are about people, such as "technician": a table per person is not saved.</summary>
    public IReadOnlyList<string> People { get; init; } = [];
}
