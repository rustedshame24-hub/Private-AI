using PrivateAI.Chat.Application.GetConversation;
using PrivateAI.Chat.Domain;
using PrivateAI.SharedKernel.Charts;
using PrivateAI.SharedKernel.Chat;
using PrivateAI.SharedKernel.Messaging;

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
            [.. conversation.Messages.Select(message => MessageResponse.From(message.Message, message.AnswerSourceLabel))]);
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
    string Role,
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
    public static MessageResponse From(Message message, string? answerSourceLabel) =>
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
            message.ToolCalls is null ? null : [.. message.ToolCalls.Select(MessageToolCallResponse.From)],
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
internal sealed record RateReplyRequest(string? Verdict, string? Reason = null, string? Correction = null);

/// <summary>What the user thinks of a reply.</summary>
/// <param name="Verdict">"right" or "wrong".</param>
/// <param name="Reason">What is wrong: wrongSource, wrongData, notAnswered or other; null when the user did not say.</param>
/// <param name="Correction">What the answer should have been; null when the user did not say.</param>
/// <param name="RatedAt">When the rating last changed.</param>
internal sealed record MessageRatingResponse(string Verdict, string? Reason, string? Correction, DateTimeOffset RatedAt)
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
/// The tool's records are not included: they may hold personal data, and the reply says what mattered.
/// </summary>
/// <param name="Arguments">What the model asked for, as text, for example barang = "kardus".</param>
/// <param name="Succeeded">False when the arguments were wrong or the data source failed.</param>
/// <param name="Chart">The chart the tool drew (one that counts, asked with jenis), counts only; null otherwise or when nothing was found.</param>
internal sealed record MessageToolCallResponse(
    string Name, IReadOnlyDictionary<string, string> Arguments, bool Succeeded, int RecordCount, MessageChartResponse? Chart)
{
    public static MessageToolCallResponse From(MessageToolCall toolCall) =>
        new(
            toolCall.Name,
            toolCall.Arguments,
            toolCall.Succeeded,
            toolCall.RecordCount,
            toolCall.Chart is null ? null : MessageChartResponse.From(toolCall.Chart));
}

/// <summary>
/// A chart to draw under a reply. Each series has one value per category: a pie has one series (one slice per
/// category); a bar chart has one bar per category, stacked from its series.
/// </summary>
/// <param name="Kind">"pie" or "bar".</param>
/// <param name="Categories">Slices or bars, in drawing order, for example "Hadir", "Sakit", "Cuti".</param>
internal sealed record MessageChartResponse(
    string Kind, string Title, IReadOnlyList<string> Categories, IReadOnlyList<ChartSeriesResponse> Series)
{
    public static MessageChartResponse From(MessageChart chart) =>
        new(
            chart.Kind switch
            {
                ChartKind.Pie => "pie",
                ChartKind.Bar => "bar",
                _ => throw new ArgumentOutOfRangeException(nameof(chart), chart.Kind, "Unknown chart kind."),
            },
            chart.Title,
            chart.Categories,
            [.. chart.Series.Select(series => new ChartSeriesResponse(series.Name, series.Values))]);
}

/// <param name="Values">One count per category of the chart, in the same order.</param>
internal sealed record ChartSeriesResponse(string Name, IReadOnlyList<int> Values);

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
