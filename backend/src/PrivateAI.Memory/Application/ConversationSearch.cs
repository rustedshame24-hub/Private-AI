using Mediator;
using PrivateAI.Chat.Contracts;
using PrivateAI.SharedKernel.Identity;
using PrivateAI.SharedKernel.Search;

namespace PrivateAI.Memory.Application;

/// <param name="Hits">Its topics in the index, the closest to the question first.</param>
/// <param name="Near">How many of them, from the first, are about what was asked. The others only come along.</param>
internal sealed record FoundConversation(ConversationRead Conversation, IReadOnlyList<TopicHit> Hits, int Near);

/// <param name="Conversations">The closest first; none when nothing about it was said in another conversation.</param>
/// <param name="IsSaidHere">Whether it was said in the conversation the question is asked in, which may be days old as well.</param>
internal sealed record ConversationsFound(IReadOnlyList<FoundConversation> Conversations, bool IsSaidHere = false);

/// <summary>Finds the earlier conversations about a topic: the index says which, the Chat module what was said in them.</summary>
public sealed class ConversationSearch(ISender sender, IConversationIndex index, ITextEmbedder embedder, ICurrentUser user, MemoryOptions options)
{
    private const int MaxConversations = 3;

    /// <summary>Enough for every question of a few conversations.</summary>
    private const int MaxTopics = 50;

    /// <summary>
    /// How much further away than the closest one a conversation may be. Without it two conversations about other things came along
    /// with the right one, and a small model mixes them.
    /// </summary>
    private const double NearlyAsClose = 0.08;

    /// <param name="topic">What was talked about, without the words that refer to talking.</param>
    /// <param name="askedIn">The conversation the question is asked in.</param>
    /// <param name="cancellationToken">Cancels the search.</param>
    /// <exception cref="EmbeddingModelException">The topic could not be turned into a search vector.</exception>
    /// <exception cref="SearchIndexException">The index could not be searched.</exception>
    internal async Task<ConversationsFound> FindAsync(string topic, Guid askedIn, CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(topic);

        var vector = await embedder.EmbedQueryAsync(topic, embedder.Recipe, cancellationToken);
        var hits = await index.SearchAsync(user.UserId, user.TenantId, vector, MaxTopics, cancellationToken);
        if (hits is not [var closest, ..] || closest.Score < options.MinScore)
        {
            return new ConversationsFound([]);
        }

        var others = hits.Where(hit => hit.ConversationId != askedIn).ToList();
        var near = Math.Max(options.MinScore, closest.Score - NearlyAsClose);
        if (others is not [var closestOther, ..] || closestOther.Score < near)
        {
            return new ConversationsFound([], IsSaidHere: closest.ConversationId == askedIn);
        }

        near = Math.Max(options.MinScore, closestOther.Score - NearlyAsClose);
        var found = others.GroupBy(hit => hit.ConversationId).Where(topics => topics.First().Score >= near).Take(MaxConversations).ToDictionary(topics => topics.Key, topics => topics.ToList());

        // One that was deleted may still be in the index for a moment: it is not read, so it is not found.
        var read = await sender.Send(new ReadConversationsQuery([.. found.Keys]), cancellationToken);
        return new ConversationsFound(
        [
            .. read
                .Where(conversation => conversation.Exchanges.Count > 0)
                .Select(conversation => (Conversation: conversation, Hits: found[conversation.ConversationId]))
                .Select(match => new FoundConversation(match.Conversation, match.Hits, match.Hits.Count(hit => hit.Score >= near))),
        ]);
    }
}
