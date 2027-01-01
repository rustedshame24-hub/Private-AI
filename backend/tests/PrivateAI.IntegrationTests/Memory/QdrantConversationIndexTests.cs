using Microsoft.Extensions.DependencyInjection;
using PrivateAI.IntegrationTests.Knowledge;
using PrivateAI.Memory.Application;
using PrivateAI.RAG;
using PrivateAI.SharedKernel.Identity;
using PrivateAI.SharedKernel.Search;
using PrivateAI.TestSupport;
using Qdrant.Client;

namespace PrivateAI.IntegrationTests.Memory;

/// <summary>The index of earlier conversations against a real Qdrant. Vectors have 4 numbers so the expected order is easy to see.</summary>
[Collection(QdrantCollectionDefinition.Name)]
public sealed class QdrantConversationIndexTests(QdrantFixture qdrant)
{
    private static readonly float[] North = [1, 0, 0, 0];
    private static readonly float[] NorthEast = [0.9f, 0.1f, 0, 0];
    private static readonly float[] East = [0, 1, 0, 0];

    private static readonly EmbeddingRecipe Recipe = new("four-numbers", "", "tanya: ");
    private static readonly TenantId Tenant = new(Guid.CreateVersion7());
    private static readonly UserId Owner = new(Guid.CreateVersion7());

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task The_closest_topics_come_first_with_their_conversation_and_place()
    {
        qdrant.SkipIfUnavailable();
        using var services = Services(NewCollectionName());
        var index = services.GetRequiredService<IConversationIndex>();
        var (first, second) = (Guid.CreateVersion7(), Guid.CreateVersion7());
        await index.ReplaceAsync(Of(first), [new TopicVector(null, NorthEast), new TopicVector(4, East)], Ct);
        await index.ReplaceAsync(Of(second), [new TopicVector(2, North)], Ct);

        var hits = await index.SearchAsync(Owner, Tenant, North, limit: 2, Ct);

        Assert.Equal([(second, (int?)2), (first, null)], hits.Select(hit => (hit.ConversationId, hit.Sequence)));
        Assert.Equal(1.0, hits[0].Score, precision: 3);
    }

    /// <summary>Filtered before the search, so nothing of another user ever takes the place of one's own.</summary>
    [Fact]
    public async Task Only_the_conversations_of_the_user_are_searched()
    {
        qdrant.SkipIfUnavailable();
        using var services = Services(NewCollectionName());
        var index = services.GetRequiredService<IConversationIndex>();
        var mine = Guid.CreateVersion7();
        await index.ReplaceAsync(Of(mine), [new TopicVector(0, East)], Ct);
        await index.ReplaceAsync(Of(Guid.CreateVersion7()) with { OwnerId = new UserId(Guid.CreateVersion7()) }, [new TopicVector(0, North)], Ct);
        await index.ReplaceAsync(Of(Guid.CreateVersion7()) with { TenantId = new TenantId(Guid.CreateVersion7()) }, [new TopicVector(0, North)], Ct);

        Assert.Equal(mine, Assert.Single(await index.SearchAsync(Owner, Tenant, North, limit: 1, Ct)).ConversationId);
    }

    [Fact]
    public async Task A_conversation_is_replaced_as_a_whole_and_removed_as_a_whole()
    {
        qdrant.SkipIfUnavailable();
        using var services = Services(NewCollectionName());
        var index = services.GetRequiredService<IConversationIndex>();
        var (changed, removed) = (Of(Guid.CreateVersion7()), Of(Guid.CreateVersion7()));
        await index.ReplaceAsync(changed, [new TopicVector(0, North), new TopicVector(2, North), new TopicVector(4, North)], Ct);
        await index.ReplaceAsync(removed, [new TopicVector(0, North), new TopicVector(2, North)], Ct);

        await index.ReplaceAsync(changed with { Version = "8/6" }, [new TopicVector(6, East)], Ct);
        await index.RemoveAsync([removed.Id, Guid.CreateVersion7()], Ct);

        Assert.Equal((changed.Id, (int?)6), Assert.Single((await index.SearchAsync(Owner, Tenant, North, 10, Ct)).Select(hit => (hit.ConversationId, hit.Sequence))));
        Assert.Equal(new Dictionary<Guid, string> { [changed.Id] = "8/6" }, await index.ListVersionsAsync(Ct));
    }

    /// <summary>It happens after every reply in it, and a question may come at any moment.</summary>
    [Fact]
    public async Task A_conversation_is_found_while_it_is_replaced()
    {
        qdrant.SkipIfUnavailable();
        using var services = Services(NewCollectionName());
        var index = services.GetRequiredService<IConversationIndex>();
        var conversation = Of(Guid.CreateVersion7());
        IReadOnlyList<TopicVector> topics = [new TopicVector(0, North), new TopicVector(2, East)];
        await index.ReplaceAsync(conversation, topics, Ct);

        var replacing = Task.Run(
            async () =>
            {
                for (var time = 0; time < 50; time++)
                {
                    await index.ReplaceAsync(conversation with { Version = $"{time}/0" }, topics, Ct);
                }
            },
            Ct);
        do
        {
            Assert.NotEmpty(await index.SearchAsync(Owner, Tenant, North, limit: 1, Ct));
        }
        while (!replacing.IsCompleted);

        await replacing;
    }

    /// <summary>More than Qdrant gives in one answer.</summary>
    [Fact]
    public async Task Every_version_is_listed()
    {
        qdrant.SkipIfUnavailable();
        using var services = Services(NewCollectionName());
        var index = services.GetRequiredService<IConversationIndex>();
        var ids = Enumerable.Range(0, 300).Select(_ => Guid.CreateVersion7()).ToList();
        await Parallel.ForEachAsync(ids, Ct, async (id, cancellationToken) => await index.ReplaceAsync(Of(id), [new TopicVector(0, North), new TopicVector(2, East)], cancellationToken));

        Assert.Equal(ids.Order(), (await index.ListVersionsAsync(Ct)).Keys.Order());
    }

    /// <summary>Vectors of two models cannot be compared. What is gone is put back from the conversations.</summary>
    [Fact]
    public async Task An_index_made_with_another_embedding_model_starts_empty()
    {
        qdrant.SkipIfUnavailable();
        var name = NewCollectionName();
        using (var before = Services(name))
        {
            await before.GetRequiredService<IConversationIndex>().ReplaceAsync(Of(Guid.CreateVersion7()), [new TopicVector(0, North)], Ct);
        }

        using (var same = Services(name))
        {
            Assert.Single(await same.GetRequiredService<IConversationIndex>().ListVersionsAsync(Ct));
        }

        using var other = Services(name, Recipe with { Model = "other-numbers" });
        Assert.Empty(await other.GetRequiredService<IConversationIndex>().ListVersionsAsync(Ct));
        Assert.Empty(await other.GetRequiredService<IConversationIndex>().SearchAsync(Owner, Tenant, North, 10, Ct));
    }

    [Fact]
    public async Task No_text_is_stored()
    {
        qdrant.SkipIfUnavailable();
        var name = NewCollectionName();
        using var services = Services(name);
        await services.GetRequiredService<IConversationIndex>().ReplaceAsync(Of(Guid.CreateVersion7()), [new TopicVector(0, North), new TopicVector(null, East)], Ct);

        var points = await services.GetRequiredService<QdrantClient>().ScrollAsync(QdrantFixture.ConversationsOf(name), limit: 10, payloadSelector: true, cancellationToken: Ct);

        Assert.Equal(
            ["conversation_id", "owner_id", "part", "sequence", "tenant_id", "version"],
            points.Result.SelectMany(point => point.Payload.Keys).Distinct().Order(StringComparer.Ordinal));
    }

    [Fact]
    public async Task A_qdrant_that_is_down_is_an_expected_failure()
    {
        using var services = Services(NewCollectionName(), url: ApiTestHost.NoQdrantUrl);

        await Assert.ThrowsAsync<SearchIndexException>(() => services.GetRequiredService<IConversationIndex>().ListVersionsAsync(Ct));
    }

    /// <summary>As the API registers it, next to the index of the documents.</summary>
    private ServiceProvider Services(string name, EmbeddingRecipe? recipe = null, string? url = null) =>
        qdrant.BuildServices(
            name,
            apiKey: url is null ? null : "test-key",
            url: url,
            configure: services => services.AddSingleton<ITextEmbedder>(new NoEmbedder(recipe ?? Recipe)).AddQdrantConversationIndex());

    private static IndexedConversation Of(Guid id) => new(id, Owner, Tenant, "2/0");

    private static string NewCollectionName() => $"test_{Guid.NewGuid():N}"[..20];

    /// <summary>Only says how vectors would be made.</summary>
    private sealed class NoEmbedder(EmbeddingRecipe recipe) : ITextEmbedder
    {
        public EmbeddingRecipe Recipe => recipe;

        public Task<IReadOnlyList<ReadOnlyMemory<float>>> EmbedDocumentsAsync(IReadOnlyList<string> texts, CancellationToken cancellationToken) =>
            throw new NotSupportedException();

        public Task<ReadOnlyMemory<float>> EmbedQueryAsync(string text, EmbeddingRecipe recipe, CancellationToken cancellationToken) =>
            throw new NotSupportedException();
    }
}
