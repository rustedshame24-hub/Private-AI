using PrivateAI.SharedKernel.Identity;
using PrivateAI.SharedKernel.Search;

namespace PrivateAI.Memory.Application;

/// <summary>
/// Finds conversations by what they are about. It only has vectors and ids, no text: what was said is read from the Chat module,
/// so a conversation that is deleted cannot come back from here. Implemented by an adapter in PrivateAI.RAG (Qdrant).
/// </summary>
/// <remarks>Made with today's embedding settings; an index that was made with others is emptied when it is first used.</remarks>
public interface IConversationIndex
{
    /// <summary>The version each conversation in the index had when it was put there.</summary>
    /// <exception cref="SearchIndexException">The index cannot be reached.</exception>
    Task<IReadOnlyDictionary<Guid, string>> ListVersionsAsync(CancellationToken cancellationToken);

    /// <summary>Puts a conversation in the index, in place of what was there of it.</summary>
    /// <param name="conversation">Whose it is, and what it says by now.</param>
    /// <param name="topics">At least one.</param>
    /// <param name="cancellationToken">Cancels the request.</param>
    /// <exception cref="SearchIndexException">The index cannot be reached.</exception>
    Task ReplaceAsync(IndexedConversation conversation, IReadOnlyList<TopicVector> topics, CancellationToken cancellationToken);

    /// <exception cref="SearchIndexException">The index cannot be reached.</exception>
    Task RemoveAsync(IReadOnlyCollection<Guid> conversationIds, CancellationToken cancellationToken);

    /// <summary>The topics closest to a question, the closest first, in the conversations of one user only.</summary>
    /// <exception cref="SearchIndexException">The index cannot be reached.</exception>
    Task<IReadOnlyList<TopicHit>> SearchAsync(
        UserId owner, TenantId tenant, ReadOnlyMemory<float> question, int limit, CancellationToken cancellationToken);
}

public sealed record IndexedConversation(Guid Id, UserId OwnerId, TenantId TenantId, string Version);

/// <param name="Sequence">The place of the question in its conversation; <c>null</c> for a fact, which has none.</param>
public sealed record TopicVector(int? Sequence, ReadOnlyMemory<float> Vector);

/// <param name="Score">How close it is to what was asked, 0 to 1.</param>
public sealed record TopicHit(Guid ConversationId, int? Sequence, double Score);
