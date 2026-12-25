using PrivateAI.Application.Connectors;
using PrivateAI.Domain.Conversations;
using PrivateAI.SharedKernel.Charts;
using PrivateAI.SharedKernel.Chat;

namespace PrivateAI.API.Contracts;

/// <summary>Body of GET /api/conversations/{id}.</summary>
internal sealed record ConversationResponse(
    Guid Id,
    string Title,
    DateTimeOffset CreatedAt,
    DateTimeOffset UpdatedAt,
    IReadOnlyList<MessageResponse> Messages)
{
    /// <param name="connectors">The registered connectors, for the labels of replies that came from one.</param>
    public static ConversationResponse From(Conversation conversation, IReadOnlyList<ConnectorSource> connectors) =>
        new(
            conversation.Id,
            conversation.Title,
            conversation.CreatedAt,
            conversation.UpdatedAt,
            [.. conversation.Messages.Select(message => MessageResponse.From(message, connectors))]);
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
/// Where a reply's answer came from: chat, documents, attendance, employees, or the id of a system registered by a
/// connector file; null for user messages and replies saved before it was kept.
/// </param>
/// <param name="AnswerSourceLabel">
/// The name to show for a connector, such as "Gudang" (its id when the connector is no longer registered); null
/// for the built-in sources, which the UI names itself.
/// </param>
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
    string? AnswerSourceLabel)
{
    /// <param name="connectors">The registered connectors, for the label of a reply that came from one.</param>
    public static MessageResponse From(Message message, IReadOnlyList<ConnectorSource> connectors) =>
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
            message.AnswerSource is { } source ? AnswerSourceNames.Of(source, message.AnswerConnector) : null,
            AnswerSourceLabels.Of(message.AnswerSource, message.AnswerConnector, connectors));
}

/// <summary>The names shown for answer sources that the UI cannot know: those of connectors.</summary>
internal static class AnswerSourceLabels
{
    /// <summary>
    /// The connector's label, or its id when it is no longer registered; <c>null</c> for the built-in sources and
    /// when there is no answer source.
    /// </summary>
    public static string? Of(AnswerSource? source, string? connectorId, IReadOnlyList<ConnectorSource> connectors) =>
        source == AnswerSource.Connector
            ? connectors.FirstOrDefault(connector => connector.Id == connectorId)?.Label ?? connectorId
            : null;
}

/// <summary>
/// A tool the model ran, for example an attendance lookup. Also the data of the "toolCall" event.
/// The tool's records are not included: they may hold personal data, and the reply says what mattered.
/// </summary>
/// <param name="Arguments">What the model asked for, as text, for example karyawan = "K-001".</param>
/// <param name="Succeeded">False when the arguments were wrong or the data source failed.</param>
/// <param name="Chart">The chart the tool drew (jumlah_absensi or jumlah_karyawan with jenis), counts only; null otherwise or when nothing was found.</param>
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
internal sealed record MessageSourceResponse(
    int Number, Guid DocumentId, string FileName, int? PageNumber, int ChunkIndex, string Text, double Score)
{
    public static IReadOnlyList<MessageSourceResponse>? FromAll(IReadOnlyList<MessageSource>? sources) =>
        sources is null ? null : [.. sources.Select(From)];

    public static MessageSourceResponse From(MessageSource source) =>
        new(source.Number, source.DocumentId, source.FileName, source.PageNumber, source.ChunkIndex, source.Text, source.Score);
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
