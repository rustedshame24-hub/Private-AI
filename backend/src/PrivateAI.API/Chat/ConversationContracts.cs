using PrivateAI.API.Description;
using PrivateAI.Chat.Application;
using PrivateAI.Chat.Application.GetConversation;
using PrivateAI.Chat.Application.GetLatestTables;
using PrivateAI.Chat.Domain;
using PrivateAI.SharedKernel.Charts;
using PrivateAI.SharedKernel.Chat;
using PrivateAI.SharedKernel.Messaging;
using PrivateAI.SharedKernel.Tables;

namespace PrivateAI.API.Chat;

/// <summary>Body of GET /api/conversations/{id}.</summary>
internal sealed record ConversationResponse(
    Guid Id,
    string Title,
    DateTimeOffset CreatedAt,
    DateTimeOffset UpdatedAt,
    IReadOnlyList<MessageResponse> Messages)
{
    public static ConversationResponse From(ConversationDetails conversation) =>
        new(
            conversation.Id,
            conversation.Title,
            conversation.CreatedAt,
            conversation.UpdatedAt,
            [.. conversation.Messages.Select(message => MessageResponse.From(message.Message, message.AnswerSourceLabel, message.ToolCalls))]);
}

/// <summary>One message. Also the data of the "done" event that ends a reply stream.</summary>
/// <param name="Role">"user" or "assistant".</param>
/// <param name="Sources">
/// Passages the reply was given, numbered as cited; empty when the documents had nothing relevant;
/// null when the documents were not searched (and always for user messages).
/// </param>
/// <param name="ToolCalls">
/// Tools the model ran for the reply, in order; empty when tools were offered but not used;
/// null when no tools were offered (and always for user messages).
/// </param>
/// <param name="AnswerSource">
/// Where a reply's answer came from: chat, documents, or the id of a system registered by a
/// connector file; null for user messages and replies saved before it was kept.
/// </param>
/// <param name="AnswerSourceLabel">
/// The name to show for a connector, such as "Gudang" (its id when the connector is no longer registered); null
/// for the built-in sources, which the UI names itself.
/// </param>
/// <param name="Choices">
/// What a reply asks the user to choose from, when their message could mean more than one question: send the letter of one as
/// the next message. They are in the content as well. Null for every other message.
/// </param>
/// <param name="Check">
/// What a reply from the documents or from earlier conversations says that those do not; empty lists when nothing was found. Null
/// for every other message, and for replies saved before they were checked.
/// </param>
/// <param name="Rating">What the user thinks of a reply; null until they say.</param>
/// <param name="EarlierConversations">
/// Earlier conversations the reply refers to, numbered as cited; empty when none was found; null for every other message.
/// </param>
/// <param name="Notes">What the reply has to do with the notes of the user; null when nothing.</param>
internal sealed record MessageResponse(
    Guid Id,
    [WordsOf<MessageRole>] string Role,
    string Content,
    string? Model,
    DateTimeOffset CreatedAt,
    GenerationStatsResponse? Stats,
    IReadOnlyList<MessageSourceResponse>? Sources,
    IReadOnlyList<MessageToolCallResponse>? ToolCalls,
    string? AnswerSource,
    string? AnswerSourceLabel,
    IReadOnlyList<MessageChoiceResponse>? Choices,
    MessageCheckResponse? Check,
    MessageRatingResponse? Rating,
    IReadOnlyList<EarlierConversationResponse>? EarlierConversations,
    NotesEvent? Notes)
{
    /// <param name="answerSourceLabel">The label of the connector a reply came from; <c>null</c> for any other message.</param>
    /// <param name="toolCalls">Its tool calls as the user is shown them; <c>null</c> when no tools were offered.</param>
    public static MessageResponse From(Message message, string? answerSourceLabel, IReadOnlyList<ShownToolCall>? toolCalls) =>
        new(
            message.Id,
            message.Role switch
            {
                MessageRole.User => "user",
                MessageRole.Assistant => "assistant",
                _ => throw new ArgumentOutOfRangeException(nameof(message), message.Role, "Unknown message role."),
            },
            message.Content,
            message.Model,
            message.CreatedAt,
            message.Stats is null ? null : GenerationStatsResponse.From(message.Stats),
            MessageSourceResponse.FromAll(message.Sources),
            toolCalls is null ? null : [.. toolCalls.Select(MessageToolCallResponse.Of)],
            message.AnswerSource?.Value,
            answerSourceLabel,
            message.Choices is null ? null : [.. message.Choices.Select(choice => new MessageChoiceResponse(choice.Letter, choice.Question))],
            message.Check is null ? null : new MessageCheckResponse(message.Check.Numbers, message.Check.Citations),
            message.Rating is null ? null : MessageRatingResponse.From(message.Rating),
            EarlierConversationResponse.FromAll(message.EarlierConversations),
            NotesEvent.From(message.Notes));
}

/// <summary>Body of PUT /api/conversations/{id}/messages/{messageId}/rating.</summary>
/// <param name="Verdict">"right" or "wrong".</param>
/// <param name="Reason">What is wrong: wrongSource, wrongData, notAnswered or other. Only for a wrong reply, and it may be left out.</param>
/// <param name="Correction">What the answer should have been. Only for a wrong reply, and it may be left out.</param>
internal sealed record RateReplyRequest(
    [WordsOf<RatingVerdict>] string? Verdict, [WordsOf<RatingReason>] string? Reason = null, string? Correction = null);

/// <summary>What the user thinks of a reply.</summary>
/// <param name="Verdict">"right" or "wrong".</param>
/// <param name="Reason">What is wrong: wrongSource, wrongData, notAnswered or other; null when the user did not say.</param>
/// <param name="Correction">What the answer should have been; null when the user did not say.</param>
/// <param name="RatedAt">When the rating last changed.</param>
internal sealed record MessageRatingResponse(
    [WordsOf<RatingVerdict>] string Verdict, [WordsOf<RatingReason>] string? Reason, string? Correction, DateTimeOffset RatedAt)
{
    public static MessageRatingResponse From(MessageRating rating) =>
        new(
            EnumCode.Of(rating.Verdict),
            rating.Reason is { } reason ? EnumCode.Of(reason) : null,
            rating.Correction,
            rating.RatedAt);
}

/// <summary>What the user should look at in a reply: code cannot tell whether it is wrong.</summary>
/// <param name="Numbers">Numbers, as the reply writes them, that are in nothing it cites and not in the question.</param>
/// <param name="Citations">Citation numbers that match none of the sources.</param>
internal sealed record MessageCheckResponse(IReadOnlyList<string> Numbers, IReadOnlyList<int> Citations);

/// <summary>One question the user may choose.</summary>
/// <param name="Letter">What to send to choose it: "A".</param>
/// <param name="Question">The whole question.</param>
internal sealed record MessageChoiceResponse(string Letter, string Question);

/// <summary>
/// A tool the model ran, for example a lookup of orders. Also the data of the "toolCall" event.
/// The tool's records are only there right after the reply, in the table: they may hold personal data, and are not saved.
/// </summary>
/// <param name="Arguments">What the model asked for, as text, for example barang = "kardus".</param>
/// <param name="Succeeded">False when the arguments were wrong or the data source failed.</param>
/// <param name="Chart">The chart the tool drew (one that counts, asked with jenis), counts only; null otherwise or when nothing was found.</param>
/// <param name="Description">
/// What was looked up, in a sentence for the user: "Pesanan rak A, 1–18 Des 2026: 42 pesanan". Null for a tool that looked nothing up,
/// such as one that says what can be asked; there is then nothing to show.
/// </param>
/// <param name="From">First day of the period it is about; null without one.</param>
/// <param name="To">Last day of the period it is about; null without one.</param>
/// <param name="KeyNumber">The number the lookup came down to, counted by code; null when that is not exactly one.</param>
/// <param name="Table">
/// Every row it found, or a row per group it counted, filled in by code; null without one. In a saved reply only counts that name nobody
/// are still here.
/// </param>
/// <param name="CanFetchRows">
/// Whether it had a table that was not saved. GET /api/conversations/{id}/messages/{messageId}/tables looks it up again.
/// </param>
internal sealed record MessageToolCallResponse(
    string Name,
    IReadOnlyDictionary<string, string> Arguments,
    bool Succeeded,
    int RecordCount,
    MessageChartResponse? Chart,
    string? Description,
    DateOnly? From,
    DateOnly? To,
    KeyNumberResponse? KeyNumber,
    DataTableResponse? Table,
    bool CanFetchRows)
{
    public static MessageToolCallResponse Of(ShownToolCall shown) =>
        new(
            shown.ToolCall.Name,
            shown.ToolCall.Arguments,
            shown.ToolCall.Succeeded,
            shown.ToolCall.RecordCount,
            shown.ToolCall.Chart is { } chart ? MessageChartResponse.From(chart, shown.Colors!) : null,
            shown.Lookup?.Text,
            shown.Lookup?.From,
            shown.Lookup?.To,
            shown.ToolCall.KeyNumber is { } number ? new KeyNumberResponse(number.Value, number.Unit) : null,
            shown.Table is { } table ? DataTableResponse.From(table) : null,
            shown.CanFetchRows);
}

/// <summary>The rows of an earlier reply as they are now. They may differ from what the reply says.</summary>
/// <param name="FetchedAt">When they were asked for.</param>
/// <param name="Tables">One for each tool call with canFetchRows.</param>
internal sealed record LatestTablesResponse(DateTimeOffset FetchedAt, IReadOnlyList<LatestTableResponse> Tables)
{
    public static LatestTablesResponse From(LatestTables latest) => new(latest.FetchedAt, [.. latest.Tables.Select(LatestTableResponse.From)]);
}

/// <param name="ToolCall">Its place in the toolCalls of the reply, from 0.</param>
/// <param name="Table">Null when there is a problem.</param>
/// <param name="Problem">
/// Why there is no table: "sourceOff", the source is turned off; "toolGone", it does not have this lookup any more; "unavailable", the system
/// did not give the data; or "nothingFound", nothing matches any more.
/// </param>
/// <param name="DataAsOf">The day the data is from when the system could not be asked now; null when it is today's.</param>
internal sealed record LatestTableResponse(int ToolCall, DataTableResponse? Table, [WordsOf<LatestTableProblem>] string? Problem, DateOnly? DataAsOf)
{
    public static LatestTableResponse From(LatestTable latest) =>
        new(
            latest.ToolCall,
            latest.Table is { } table ? DataTableResponse.From(table) : null,
            latest.Problem is { } problem ? EnumCode.Of(problem) : null,
            latest.DataAsOf);
}

/// <summary>A table to show above a reply.</summary>
/// <param name="Rows">In each row one cell per column, in the same order; null for a value the data does not have.</param>
/// <param name="TotalRows">How many rows there were. More than there are in Rows means that only the first ones are here.</param>
internal sealed record DataTableResponse(IReadOnlyList<TableColumnResponse> Columns, IReadOnlyList<IReadOnlyList<string?>> Rows, int TotalRows)
{
    public static DataTableResponse From(DataTable table) =>
        new([.. table.Columns.Select(column => new TableColumnResponse(column.Name, EnumCode.Of(column.Kind), column.Unit))], table.Rows, table.TotalRows);
}

/// <param name="Name">What to write above it.</param>
/// <param name="Kind">
/// What its cells are: "text"; "number", with a decimal point; "date", as yyyy-MM-dd; "time", as HH:mm; or "moment", a day, week, month
/// or year written as the categories of a chart are.
/// </param>
/// <param name="Unit">What its numbers are, such as "tahun" or "%"; null when the name says it.</param>
internal sealed record TableColumnResponse(string Name, [WordsOf<TableColumnKind>] string Kind, string? Unit);

/// <summary>The one number a lookup came down to, such as "1.320 pesanan".</summary>
/// <param name="Value">As the user reads it: "1.320", "37,8", "94%", "07:58".</param>
/// <param name="Unit">What it is a number of; null when the value says it.</param>
internal sealed record KeyNumberResponse(string Value, string? Unit);

/// <summary>
/// A chart to draw under a reply. Each series has one value per category: a pie has one series (one slice per
/// category); a bar chart has one bar per category, stacked from its series or, when grouped, with a bar for each; a line chart has a line
/// per series along categories that are points in time.
/// </summary>
/// <param name="Kind">"pie", "bar", "line" or "groupedBar". One the client does not know can be shown as a table of its numbers.</param>
/// <param name="Categories">Slices or bars, in drawing order, for example "Terkirim", "Tertunda", "Batal".</param>
/// <param name="CategoryColors">
/// The color of each category, for a chart with one series: a place in the palette from 1, or null for the color of what has no place
/// of its own. A value such as a status has the same color in every chart.
/// </param>
/// <param name="Unit">What the values are, such as "menit" or "%"; null when that is not known or the values say it.</param>
/// <param name="IsTimeOfDay">Whether the values are times of day, in minutes after midnight.</param>
/// <param name="Note">Why it is not of the kind that was asked for, for the user to read with the chart; null when it is.</param>
internal sealed record MessageChartResponse(
    [WordsOf<ChartKind>] string Kind,
    string Title,
    IReadOnlyList<string> Categories,
    IReadOnlyList<ChartSeriesResponse> Series,
    IReadOnlyList<int?> CategoryColors,
    string? Unit,
    bool IsTimeOfDay,
    string? Note)
{
    public static MessageChartResponse From(MessageChart chart, ChartColors colors) =>
        new(
            EnumCode.Of(chart.Kind),
            chart.Title,
            chart.Categories,
            [.. chart.Series.Zip(colors.Series, (series, color) => new ChartSeriesResponse(series.Name, series.Values, color))],
            colors.Categories,
            chart.Unit,
            chart.IsTimeOfDay,
            chart.Note);
}

/// <param name="Values">One count per category of the chart, in the same order.</param>
/// <param name="Color">The color of the series, for a chart with several: see CategoryColors.</param>
internal sealed record ChartSeriesResponse(string Name, IReadOnlyList<int> Values, int? Color);

/// <summary>A document passage a reply can cite as [Number].</summary>
/// <param name="PageNumber">Page in a PDF; null for other files.</param>
/// <param name="Version">Version of the document that was read; null in replies saved before it was kept.</param>
/// <param name="UploadedAt">When that version was uploaded; null in replies saved before it was kept.</param>
internal sealed record MessageSourceResponse(
    int Number,
    Guid DocumentId,
    string FileName,
    int? PageNumber,
    int ChunkIndex,
    string Text,
    double Score,
    int? Version,
    DateTimeOffset? UploadedAt)
{
    public static IReadOnlyList<MessageSourceResponse>? FromAll(IReadOnlyList<MessageSource>? sources) =>
        sources is null ? null : [.. sources.Select(From)];

    public static MessageSourceResponse From(MessageSource source) =>
        new(
            source.Number,
            source.DocumentId,
            source.FileName,
            source.PageNumber,
            source.ChunkIndex,
            source.Text,
            source.Score,
            source.Version,
            source.UploadedAt);
}

/// <summary>A conversation a reply can cite as [Number].</summary>
/// <param name="ConversationId">To open it; it may have been deleted since.</param>
/// <param name="Title">Its title when the reply was written.</param>
/// <param name="At">When that what the reply is about was said.</param>
internal sealed record EarlierConversationResponse(int Number, Guid ConversationId, string Title, DateTimeOffset At)
{
    public static IReadOnlyList<EarlierConversationResponse>? FromAll(IReadOnlyList<EarlierConversation>? conversations) =>
        conversations is null
            ? null
            : [.. conversations.Select(conversation => new EarlierConversationResponse(
                conversation.Number, conversation.ConversationId, conversation.Title, conversation.At))];
}

internal sealed record GenerationStatsResponse(
    int PromptTokens,
    int CompletionTokens,
    double DurationSeconds,
    double TokensPerSecond)
{
    public static GenerationStatsResponse From(GenerationStats stats) =>
        new(
            stats.PromptTokens,
            stats.CompletionTokens,
            stats.Duration.TotalSeconds,
            Math.Round(stats.TokensPerSecond, 1));
}
