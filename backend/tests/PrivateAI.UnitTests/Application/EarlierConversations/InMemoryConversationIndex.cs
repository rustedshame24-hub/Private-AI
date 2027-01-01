using PrivateAI.Memory.Application;
using PrivateAI.SharedKernel.Identity;

namespace PrivateAI.UnitTests.Application.EarlierConversations;

/// <summary>The index as a list. Two vectors are as close as their product says, as in the real one.</summary>
internal sealed class InMemoryConversationIndex : IConversationIndex
{
    public Dictionary<Guid, (IndexedConversation Conversation, IReadOnlyList<TopicVector> Topics)> Indexed { get; } = [];

    /// <summary>Thrown by everything when set, as an index that is down would.</summary>
    public Exception? Failure { get; set; }

    public int Attempts { get; private set; }

    public Task<IReadOnlyDictionary<Guid, string>> ListVersionsAsync(CancellationToken cancellationToken)
    {
        ThrowIfDown();
        return Task.FromResult<IReadOnlyDictionary<Guid, string>>(Indexed.ToDictionary(entry => entry.Key, entry => entry.Value.Conversation.Version));
    }

    public Task ReplaceAsync(IndexedConversation conversation, IReadOnlyList<TopicVector> topics, CancellationToken cancellationToken)
    {
        ThrowIfDown();
        Indexed[conversation.Id] = (conversation, topics);
        return Task.CompletedTask;
    }

    public Task RemoveAsync(IReadOnlyCollection<Guid> conversationIds, CancellationToken cancellationToken)
    {
        ThrowIfDown();
        foreach (var id in conversationIds)
        {
            Indexed.Remove(id);
        }

        return Task.CompletedTask;
    }

    public Task<IReadOnlyList<TopicHit>> SearchAsync(
        UserId owner, TenantId tenant, ReadOnlyMemory<float> question, int limit, CancellationToken cancellationToken)
    {
        ThrowIfDown();
        return Task.FromResult<IReadOnlyList<TopicHit>>(
        [
            .. Indexed.Values
                .Where(entry => entry.Conversation.OwnerId == owner && entry.Conversation.TenantId == tenant)
                .SelectMany(entry => entry.Topics.Select(topic => new TopicHit(entry.Conversation.Id, topic.Sequence, Closeness(topic.Vector, question))))
                .OrderByDescending(hit => hit.Score)
                .Take(limit),
        ]);
    }

    private static double Closeness(ReadOnlyMemory<float> left, ReadOnlyMemory<float> right) =>
        left.ToArray().Zip(right.ToArray(), (a, b) => (double)a * b).Sum();

    private void ThrowIfDown()
    {
        Attempts++;
        if (Failure is not null)
        {
            throw Failure;
        }
    }
}
