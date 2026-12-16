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
internal sealed record MessageResponse(
    Guid Id,
    string Role,
    string Content,
    string? Model,
    DateTimeOffset CreatedAt,
    GenerationStatsResponse? Stats)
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
            message.Stats is null ? null : GenerationStatsResponse.From(message.Stats));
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
