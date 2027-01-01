using PrivateAI.Chat.Application.Summaries;
using PrivateAI.Chat.Domain;

namespace PrivateAI.Chat.Application;

/// <summary>
/// Reads conversations for queries; nothing it returns can be saved. Implemented in PrivateAI.Infrastructure
/// (PostgreSQL). Commands load and change conversations through <see cref="IConversationRepository"/>.
/// </summary>
public interface IConversationReadOnlyRepository
{
    /// <summary>Lists conversations for the sidebar, most recently updated first.</summary>
    /// <param name="limit">Maximum number of conversations to return.</param>
    /// <param name="cancellationToken">Cancels the read.</param>
    Task<IReadOnlyList<ConversationSummary>> ListAsync(int limit, CancellationToken cancellationToken);

    /// <summary>
    /// Which conversations have messages no summary is about, the latest first? Of every user: the background worker asks, and
    /// then summarises each as its owner.
    /// </summary>
    Task<IReadOnlyList<UnsummarisedConversation>> ListUnsummarisedAsync(CancellationToken cancellationToken);

    /// <summary>Which conversations are there, and how much does each say by now? Of every user, for background work.</summary>
    Task<IReadOnlyList<SavedConversationVersion>> ListVersionsAsync(CancellationToken cancellationToken);

    /// <summary>The titles of these conversations; one that does not exist for the current user is left out.</summary>
    Task<IReadOnlyDictionary<Guid, string>> GetTitlesAsync(IReadOnlyCollection<Guid> ids, CancellationToken cancellationToken);

    /// <summary>Reads a conversation with all its messages in order and its summary, or <c>null</c> when it does not exist.</summary>
    Task<Conversation?> GetAsync(Guid id, CancellationToken cancellationToken);
}
