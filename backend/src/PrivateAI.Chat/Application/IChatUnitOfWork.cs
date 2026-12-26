namespace PrivateAI.Chat.Application;

/// <summary>
/// Saves what a command changed through <see cref="IConversationRepository"/>, as one transaction. Only command handlers
/// take it, so each use case shows where its data is written. Implemented in PrivateAI.Infrastructure (PostgreSQL).
/// </summary>
public interface IChatUnitOfWork
{
    /// <summary>Writes added conversations and new messages of loaded conversations, all or nothing.</summary>
    /// <exception cref="ConversationConflictException">Another request added a message to the same conversation first.</exception>
    Task SaveChangesAsync(CancellationToken cancellationToken);
}
