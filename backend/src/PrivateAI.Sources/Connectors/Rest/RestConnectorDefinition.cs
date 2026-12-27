using PrivateAI.SharedKernel.Chat;

namespace PrivateAI.Sources.Connectors.Rest;

/// <summary>
/// A system that only has a REST API, as its connector file describes it (ADR-0028): where its rows are, what can be asked
/// about them, and what the model is told. The rows are filtered, counted and drawn here, so the model never does.
/// </summary>
/// <param name="Url">The paths of <paramref name="Data"/> are below it.</param>
/// <param name="ApiKeyHeader">The request header that carries the key; <c>null</c> when the system asks for none.</param>
/// <param name="Data">The lists the system gives, by the name the file uses for them.</param>
public sealed record RestConnectorDefinition(
    string Id,
    Uri Url,
    TimeSpan Timeout,
    string? ApiKeyHeader,
    ConnectorSource Source,
    IReadOnlyDictionary<string, RestData> Data,
    RestCatalog Catalog,
    RestTools Tools,
    RestTexts Texts) : ConnectorDefinition(Id, Url, Timeout, Source)
{
    public override string Type => RestConnectorReader.RestType;

    public override bool NeedsToken => ApiKeyHeader is not null;

    public override bool AsksFor(string tool) => Tools.Names.Contains(tool);
}

/// <summary>One list the system gives.</summary>
/// <param name="Path">Below the system's address, such as "api/barang".</param>
/// <param name="Rows">The property of the answer that holds the list; <c>null</c> when the answer is the list.</param>
/// <param name="Paging">How to ask for one page; <c>null</c> when the whole list comes at once.</param>
public sealed record RestData(string Path, string? Rows, RestPaging? Paging, IReadOnlyList<RestColumn> Columns);

/// <summary>Pages are asked for by number, the first being 1, until one is empty.</summary>
public sealed record RestPaging(string PageParameter, string SizeParameter, int RowsPerPage);

/// <summary>One value of a row.</summary>
/// <param name="Name">The property's name in the system's JSON.</param>
/// <param name="IsRequired">A row without it cannot be used, so the whole answer is refused.</param>
public sealed record RestColumn(string Name, RestColumnType Type, bool IsRequired);

public enum RestColumnType
{
    Text,

    /// <summary>Written as yyyy-MM-dd.</summary>
    Date,
}

/// <summary>What the rows are, what can be asked about them, and how they are written for the model.</summary>
/// <param name="Data">Which list of <see cref="RestConnectorDefinition.Data"/> the rows are from.</param>
/// <param name="Noun">The word counted in group lines, in the users' language: "3 barang".</param>
/// <param name="Item">One row, in English: "item".</param>
/// <param name="Items">Several rows, in English: "items".</param>
/// <param name="System">Where the data is from, as the lines name it: "the warehouse system".</param>
/// <param name="ListNote">Said once before a list; for example what an identifier means.</param>
/// <param name="Name">A row's name, where every match is named.</param>
/// <param name="Identify">A row in a count line.</param>
/// <param name="Order">The columns the rows are ordered by when nothing else was asked.</param>
/// <param name="Missing">Written for a value the row does not have.</param>
/// <param name="Line">A row with every detail; the parts are joined with "; ".</param>
/// <param name="AsksForAll">What a filter may hold that asks for every row: "semua barang".</param>
/// <param name="ItemField">The field that names the rows themselves; other fields are looked for first.</param>
public sealed record RestCatalog(
    string Data,
    string Noun,
    string Item,
    string Items,
    string System,
    string? ListNote,
    TextTemplate Name,
    TextTemplate Identify,
    IReadOnlyList<string> Order,
    string Missing,
    IReadOnlyList<RestLinePart> Line,
    RestLimits Limits,
    IReadOnlyList<string> AsksForAll,
    string? ItemField,
    IReadOnlyList<RestField> Fields);

/// <summary>One part of a row's line.</summary>
/// <param name="Else">Written instead when a value of <paramref name="Text"/> is missing; without it, the missing word is.</param>
public sealed record RestLinePart(TextTemplate Text, TextTemplate? Else);

/// <summary>How much of a result the model gets.</summary>
/// <param name="TokensPerRow">About how many tokens one line takes, to keep room for them.</param>
public sealed record RestLimits(int Rows, int ChartCategories, int TokensPerRow);

/// <summary>The tools the model chooses from.</summary>
public sealed record RestTools(RestTool List, RestTool Count, RestHelpTool Help)
{
    public IReadOnlyList<string> Names => [List.Name, Count.Name, Help.Name];
}

/// <param name="Arguments">What the model is told about the arguments that are not fields, by name, in the file's order.</param>
public sealed record RestTool(string Name, string Description, IReadOnlyDictionary<string, string> Arguments);

/// <summary>The tool that says what can be asked.</summary>
/// <param name="Lines">Added below the text, each only when it applies.</param>
public sealed record RestHelpTool(string Name, string Description, string Text, IReadOnlyList<RestLine> Lines);

/// <summary>What the model is told around the tools.</summary>
/// <param name="Instructions">For choosing a tool; may name <see cref="Today"/> and <see cref="Weekday"/>.</param>
public sealed record RestTexts(TextTemplate Instructions, RestAnswer Answer, RestFollowUp FollowUp)
{
    /// <summary>The user's date in a text, as in "Today is {today}".</summary>
    public const string Today = "today";

    /// <summary>The name of that day, in English.</summary>
    public const string Weekday = "weekday";
}

/// <summary>What the model is told when it answers from the data.</summary>
/// <param name="Asked">Who was asked for what: "The warehouse system was asked for its goods to answer the user's question".</param>
/// <param name="Tag">The tag the data is wrapped in.</param>
/// <param name="ChartCounts">What the numbers of a chart can be, in English: "goods"; <c>null</c> for the catalog's items.</param>
public sealed record RestAnswer(string Asked, string Tag, IReadOnlyList<RestLine> Rules, string? ChartCounts);

/// <summary>What a rewritten follow-up question is about; see <see cref="SharedKernel.Tools.FollowUpGuide"/>.</summary>
public sealed record RestFollowUp(string About, string Topic, IReadOnlyList<string> Rules, IReadOnlyList<string> Examples);

/// <summary>A line that is only said when it applies.</summary>
/// <param name="OnlyWith">Said only while every one of these sources can be asked.</param>
/// <param name="OnlyWithout">Said only while none of these sources can be asked.</param>
public sealed record RestLine(string Text, RestLineCondition When, IReadOnlyList<SourceId> OnlyWith, IReadOnlyList<SourceId> OnlyWithout);

/// <summary>What the data must hold for a line to be said.</summary>
public enum RestLineCondition
{
    Always,

    /// <summary>The data lists rows.</summary>
    List,

    /// <summary>The data counts rows per group.</summary>
    Count,
}
