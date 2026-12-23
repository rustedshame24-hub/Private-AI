namespace PrivateAI.Application.Conversations;

/// <summary>
/// One row of the conversation list. A read model: it is queried directly instead of loading
/// whole conversations with every message just to show their titles.
/// </summary>
public sealed record ConversationSummary(
    Guid Id,
    string Title,
    DateTimeOffset CreatedAt,
    DateTimeOffset UpdatedAt,
    int MessageCount);
