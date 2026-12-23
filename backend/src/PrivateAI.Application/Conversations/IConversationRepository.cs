using PrivateAI.Domain.Conversations;

namespace PrivateAI.Application.Conversations;

/// <summary>
/// Stores and loads conversations. Implemented in PrivateAI.Infrastructure (PostgreSQL);
/// use cases only see this interface.
/// </summary>
public interface IConversationRepository
{
    /// <summary>Loads a conversation with all its messages in order, or <c>null</c> when it does not exist.</summary>
    Task<Conversation?> GetAsync(Guid id, CancellationToken cancellationToken);

    /// <summary>Lists conversations for the sidebar, most recently updated first.</summary>
    /// <param name="limit">Maximum number of conversations to return.</param>
    Task<IReadOnlyList<ConversationSummary>> ListAsync(int limit, CancellationToken cancellationToken);

    /// <summary>Marks a new conversation to be inserted by the next <see cref="SaveChangesAsync"/>.</summary>
    void Add(Conversation conversation);

    /// <summary>Deletes a conversation and all its messages immediately.</summary>
    /// <returns><c>false</c> when there was no such conversation.</returns>
    Task<bool> DeleteAsync(Guid id, CancellationToken cancellationToken);

    /// <summary>Writes added conversations and new messages of loaded conversations, all or nothing.</summary>
    /// <exception cref="ConversationConflictException">Another request added a message to the same conversation first.</exception>
    Task SaveChangesAsync(CancellationToken cancellationToken);
}
