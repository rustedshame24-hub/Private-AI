using PrivateAI.Chat.Domain;

namespace PrivateAI.Chat.Application;

/// <summary>
/// Loads, adds and deletes conversations, for commands; <see cref="IChatUnitOfWork"/> saves them. Implemented in PrivateAI.Infrastructure (PostgreSQL); use cases only
/// see this interface. Queries read through <see cref="IConversationReadOnlyRepository"/>.
/// </summary>
public interface IConversationRepository
{
    /// <summary>Loads a conversation with all its messages in order and its summary, or <c>null</c> when it does not exist.</summary>
    Task<Conversation?> GetAsync(Guid id, CancellationToken cancellationToken);

    /// <summary>Marks a new conversation to be inserted by the next <see cref="IChatUnitOfWork.SaveChangesAsync"/>.</summary>
    void Add(Conversation conversation);

    /// <summary>Deletes a conversation with its messages and summary immediately, without waiting for the unit of work.</summary>
    /// <returns><c>false</c> when there was no such conversation.</returns>
    Task<bool> DeleteAsync(Guid id, CancellationToken cancellationToken);
}
