using PrivateAI.Domain.Conversations;

namespace PrivateAI.API.Contracts;

/// <summary>Body of GET /api/conversations/{id}.</summary>
internal sealed record ConversationResponse(
    Guid Id,
    string Title,
    DateTimeOffset CreatedAt,
    DateTimeOffset UpdatedAt,
    IReadOnlyList<MessageResponse> Messages)
{
    public static ConversationResponse From(Conversation conversation) =>
        new(
            conversation.Id,
            conversation.Title,
            conversation.CreatedAt,
            conversation.UpdatedAt,
            [.. conversation.Messages.Select(MessageResponse.From)]);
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
internal sealed record MessageResponse(
    Guid Id,
    string Role,
    string Content,
    string? Model,
    DateTimeOffset CreatedAt,
    GenerationStatsResponse? Stats,
    IReadOnlyList<MessageSourceResponse>? Sources,
    IReadOnlyList<MessageToolCallResponse>? ToolCalls)
{
    public static MessageResponse From(Message message) =>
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
            message.ToolCalls is null ? null : [.. message.ToolCalls.Select(MessageToolCallResponse.From)]);
}

/// <summary>
/// A tool the model ran, for example an attendance lookup. Also the data of the "toolCall" event.
/// The tool's result is not included: it may hold personal data, and the reply says what mattered.
/// </summary>
/// <param name="Arguments">What the model asked for, as text, for example karyawan = "K-001".</param>
/// <param name="Succeeded">False when the arguments were wrong or the data source failed.</param>
internal sealed record MessageToolCallResponse(
    string Name, IReadOnlyDictionary<string, string> Arguments, bool Succeeded, int RecordCount)
{
    public static MessageToolCallResponse From(MessageToolCall toolCall) =>
        new(toolCall.Name, toolCall.Arguments, toolCall.Succeeded, toolCall.RecordCount);
}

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
