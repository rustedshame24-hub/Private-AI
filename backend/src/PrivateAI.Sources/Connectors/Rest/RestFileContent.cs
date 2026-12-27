namespace PrivateAI.Sources.Connectors.Rest;

// The file as written; every value is optional here, so the reader can name what is missing. The dictionaries keep the
// order of the file: it is the order the model is given the fields and arguments in.

internal sealed record RestFileContent(
    string? Id,
    string? Type,
    string? Url,
    int? TimeoutSeconds,
    int? Retries,
    int? FailuresBeforePause,
    int? PauseSeconds,
    AuthContent? Auth,
    RestSourceContent? Source,
    OrderedDictionary<string, DataContent?>? Data,
    CatalogContent? Catalog,
    ToolsContent? Tools,
    TextsContent? Texts,
    List<TestQuestionContent?>? TestQuestions) : IConnectorFileContent;

internal sealed record AuthContent(string? Type, string? Header);

internal sealed record RestSourceContent(
    string? Label,
    string? System,
    string? About,
    string? Name,
    int? Order,
    string? Description,
    List<string?>? Examples,
    List<PickerLineContent?>? ExampleLines,
    List<PickerLineContent?>? Rules,
    CapabilityContent? Capability);

internal sealed record PickerLineContent(int? Order, string? Text, List<string?>? OnlyWith);

internal sealed record CapabilityContent(int? Order, string? Text, string? Charts);

internal sealed record DataContent(
    string? Path, string? Rows, PagingContent? Paging, OrderedDictionary<string, string?>? Columns, List<string?>? Required);

internal sealed record PagingContent(string? PageParameter, string? SizeParameter, int? RowsPerPage);

internal sealed record CatalogContent(
    string? Data,
    string? Noun,
    string? Item,
    string? Items,
    string? System,
    string? ListNote,
    string? Name,
    string? Identify,
    List<string?>? Order,
    string? Missing,
    List<LinePartContent?>? Line,
    LimitsContent? Limits,
    OrderedDictionary<string, List<string?>?>? WordLists,
    List<string?>? AsksForAll,
    string? ItemField,
    OrderedDictionary<string, FieldContent?>? Fields);

internal sealed record LinePartContent(string? Text, string? Else);

internal sealed record LimitsContent(int? Rows, int? ChartCategories, int? TokensPerRow);

internal sealed record FieldContent(
    string? Kind,
    string? Label,
    string? Column,
    List<string?>? Words,
    string? Description,
    string? CodeColumn,
    bool? Several,
    List<string?>? IgnoresAny,
    List<string?>? IgnoresOnly,
    List<string?>? Ladder,
    string? DropsPrefix,
    string? Unit,
    int? GroupSize,
    int? FirstGroup,
    string? Explain,
    List<string?>? Superlatives,
    string? Turns);

internal sealed record ToolsContent(ToolContent? List, ToolContent? Count, HelpToolContent? Help);

internal sealed record ToolContent(string? Name, string? Description, OrderedDictionary<string, string?>? Arguments);

internal sealed record HelpToolContent(string? Name, string? Description, string? Text, List<LineContent?>? Lines);

internal sealed record TextsContent(string? Instructions, AnswerContent? Answer, FollowUpContent? FollowUp);

internal sealed record AnswerContent(string? Asked, string? Tag, string? ChartCounts, List<LineContent?>? Rules);

internal sealed record FollowUpContent(string? About, string? Topic, List<string?>? Rules, List<string?>? Examples);

internal sealed record LineContent(string? Text, string? When, List<string?>? OnlyWith, List<string?>? OnlyWithout);
