using System.Text.Json;
using System.Text.Json.Serialization;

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
    string? DataName,
    List<string?>? DataWords,
    string? Everything,
    List<string?>? Examples,
    List<PickerLineContent?>? ExampleLines,
    List<PickerLineContent?>? Rules,
    CapabilityContent? Capability);

internal sealed record PickerLineContent(int? Order, string? Text, List<string?>? OnlyWith);

internal sealed record CapabilityContent(int? Order, string? Text, string? Charts);

internal sealed record DataContent(
    string? Path,
    string? Rows,
    PagingContent? Paging,
    PeriodContent? Period,
    OrderedDictionary<string, ColumnContent?>? Columns,
    List<string?>? Required);

internal sealed record PeriodContent(string? Column, string? FromParameter, string? ToParameter, string? Per, bool? SkipsFetchDay);

/// <summary>A column as its type alone, "text", or with more about it: { "type": "text", "oneOf": ["Selesai", "Tertunda"] }.</summary>
[JsonConverter(typeof(ColumnContentConverter))]
internal sealed record ColumnContent(string? Type, List<string?>? OneOf);

internal sealed class ColumnContentConverter : JsonConverter<ColumnContent>
{
    public override ColumnContent? Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options) => reader.TokenType switch
    {
        JsonTokenType.String => new ColumnContent(reader.GetString(), OneOf: null),
        JsonTokenType.StartObject => JsonSerializer.Deserialize<Described>(ref reader, options) is { } column ? new ColumnContent(column.Type, column.OneOf) : null,
        _ => throw new JsonException(), // System.Text.Json adds what it was and where
    };

    public override void Write(Utf8JsonWriter writer, ColumnContent value, JsonSerializerOptions options) =>
        throw new NotSupportedException("A connector file is only read.");

    private sealed record Described(string? Type, List<string?>? OneOf);
}

internal sealed record PagingContent(string? PageParameter, string? SizeParameter, int? RowsPerPage);

internal sealed record CatalogContent(
    string? Data,
    string? Subject,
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
    AskedPeriodContent? Period,
    JoinContent? Join,
    RollupContent? Rollup,
    DistinctContent? Distinct,
    OrderedDictionary<string, ConditionContent?>? Conditions,
    ChartsContent? Charts,
    List<GroupDetailContent?>? GroupDetail,
    OrderedDictionary<string, string?>? Table,
    OrderedDictionary<string, FieldContent?>? Fields);

internal sealed record LinePartContent(string? Text, string? Else, List<string?>? When, string? Separator);

internal sealed record AskedPeriodContent(string? Field, string? From, string? To, int? MaxMonths);

internal sealed record JoinContent(string? Data, string? On);

internal sealed record RollupContent(
    int? FromMonths,
    string? Data,
    string? Weight,
    string? Item,
    string? Items,
    string? Identify,
    List<string?>? Order,
    string? CountedFrom,
    string? OnlyCounts,
    OrderedDictionary<string, string?>? Fields);

internal sealed record DistinctContent(string? Noun, string? Column, string? Name, List<string?>? Words, bool? PerDayWhenNarrowed);

internal sealed record ConditionContent(string? Field, string? Value, List<string?>? Words);

internal sealed record ChartsContent(
    string? SplitBy, string? SplitNote, List<string?>? NarrowedBy, bool? FoldsSmallSlices, PieShowsContent? PieShows);

internal sealed record PieShowsContent(string? Per, string? Counts, string? Note);

internal sealed record GroupDetailContent(string? Condition, bool? Lists, string? With);

internal sealed record LimitsContent(int? Rows, int? ChartCategories, int? TokensPerRow);

internal sealed record FieldContent(
    string? Kind,
    string? Label,
    string? From,
    string? Column,
    List<string?>? Words,
    string? Description,
    string? CodeColumn,
    bool? Several,
    List<string?>? IgnoresAny,
    List<string?>? IgnoresOnly,
    string? GroupLabel,
    List<string?>? Ladder,
    List<string?>? DropsPrefix,
    OrderedDictionary<string, List<string?>?>? Aliases,
    List<string?>? EveryValue,
    bool? PerDay,
    string? Unit,
    int? GroupSize,
    int? FirstGroup,
    string? Explain,
    List<string?>? Superlatives,
    string? Turns,
    string? Limit,
    OrderedDictionary<string, string?>? OnlyWhere,
    string? Flag,
    List<string?>? Names);

internal sealed record ToolsContent(ToolContent? List, ToolContent? Count, HelpToolContent? Help);

internal sealed record ToolContent(string? Name, string? Description, ShownContent? Shown, OrderedDictionary<string, string?>? Arguments);

internal sealed record HelpToolContent(string? Name, string? Description, string? Text, List<LineContent?>? Lines, HelpAnswerContent? Answer);

internal sealed record HelpAnswerContent(string? Asked, string? Tag, List<LineContent?>? Rules);

internal sealed record TextsContent(string? Instructions, AnswerContent? Answer, FollowUpContent? FollowUp);

internal sealed record AnswerContent(string? Asked, string? Tag, string? ChartCounts, List<LineContent?>? Rules);

internal sealed record FollowUpContent(
    string? About,
    string? Topic,
    List<string?>? Rules,
    List<string?>? Examples,
    List<string?>? Keeps,
    AboutEveryoneContent? AboutEveryone);

internal sealed record AboutEveryoneContent(List<string?>? Words, string? NeverAdds);

internal sealed record LineContent(string? Text, string? When, List<string?>? OnlyWith, List<string?>? OnlyWithout);
