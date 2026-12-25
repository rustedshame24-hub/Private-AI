using Microsoft.Extensions.DependencyInjection;
using PrivateAI.Knowledge.Application;
using PrivateAI.Knowledge.Contracts;
using PrivateAI.TestSupport;
using Qdrant.Client;

namespace PrivateAI.IntegrationTests.Knowledge;

/// <summary>
/// The Qdrant adapter against a real Qdrant. Vectors have 4 numbers so the expected order is easy to
/// see; each test gets its own collection.
/// </summary>
[Collection(QdrantCollectionDefinition.Name)]
public sealed class QdrantKnowledgeIndexTests(QdrantFixture qdrant)
{
    private static readonly float[] North = [1, 0, 0, 0];
    private static readonly float[] NorthEast = [0.9f, 0.1f, 0, 0];
    private static readonly float[] East = [0, 1, 0, 0];

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    // --- Search ---

    [Fact]
    public async Task Search_returns_the_closest_chunks_first_with_everything_needed_to_cite_them()
    {
        qdrant.SkipIfUnavailable();
        using var services = qdrant.BuildServices(NewCollectionName());
        var index = services.GetRequiredService<IKnowledgeIndex>();
        var sop = Guid.CreateVersion7();
        var notes = Guid.CreateVersion7();
        await index.UpsertAsync(
        [
            new KnowledgeChunk(sop, 0, 1, "Matikan heater.", North),
            new KnowledgeChunk(notes, 4, 2, "Hampir sama.", NorthEast),
            new KnowledgeChunk(sop, 1, 2, "Topik lain.", East),
        ], Ct);

        var hits = await index.SearchAsync(North, limit: 2, minScore: 0, Ct);

        Assert.Equal(2, hits.Count);
        Assert.Equal((sop, 0, (int?)1, "Matikan heater."), (hits[0].DocumentId, hits[0].ChunkIndex, hits[0].PageNumber, hits[0].Text));
        Assert.Equal(1.0, hits[0].Score, precision: 3);
        Assert.Equal((notes, 4), (hits[1].DocumentId, hits[1].ChunkIndex));
        Assert.True(hits[1].Score < hits[0].Score);
    }

    [Fact]
    public async Task Chunks_below_the_minimum_score_are_left_out()
    {
        qdrant.SkipIfUnavailable();
        using var services = qdrant.BuildServices(NewCollectionName());
        var index = services.GetRequiredService<IKnowledgeIndex>();
        var document = Guid.CreateVersion7();
        await index.UpsertAsync(
            [new KnowledgeChunk(document, 0, 1, "Dekat.", NorthEast), new KnowledgeChunk(document, 1, 1, "Jauh.", East)], Ct);

        var hits = await index.SearchAsync(North, limit: 10, minScore: 0.5, Ct);

        Assert.Equal("Dekat.", Assert.Single(hits).Text);
    }

    [Fact]
    public async Task Chunk_without_page_number_comes_back_without_one()
    {
        qdrant.SkipIfUnavailable();
        using var services = qdrant.BuildServices(NewCollectionName());
        var index = services.GetRequiredService<IKnowledgeIndex>();
        await index.UpsertAsync([new KnowledgeChunk(Guid.CreateVersion7(), 0, null, "# Catatan", North)], Ct);

        var hit = Assert.Single(await index.SearchAsync(North, 5, 0, Ct));

        Assert.Null(hit.PageNumber);
    }

    [Fact]
    public async Task Empty_collection_finds_nothing()
    {
        qdrant.SkipIfUnavailable();
        using var services = qdrant.BuildServices(NewCollectionName());

        Assert.Empty(await services.GetRequiredService<IKnowledgeIndex>().SearchAsync(North, 5, 0, Ct));
    }

    // --- Writing and deleting ---

    [Fact]
    public async Task Writing_the_same_chunk_again_replaces_it_instead_of_adding_a_copy()
    {
        qdrant.SkipIfUnavailable();
        using var services = qdrant.BuildServices(NewCollectionName());
        var index = services.GetRequiredService<IKnowledgeIndex>();
        var document = Guid.CreateVersion7();
        await index.UpsertAsync([new KnowledgeChunk(document, 0, 1, "Versi lama.", North)], Ct);

        await index.UpsertAsync([new KnowledgeChunk(document, 0, 1, "Versi baru.", North)], Ct);

        Assert.Equal("Versi baru.", Assert.Single(await index.SearchAsync(North, 10, 0, Ct)).Text);
    }

    [Fact]
    public async Task Deleting_a_document_removes_only_its_own_chunks()
    {
        qdrant.SkipIfUnavailable();
        using var services = qdrant.BuildServices(NewCollectionName());
        var index = services.GetRequiredService<IKnowledgeIndex>();
        var removed = Guid.CreateVersion7();
        var kept = Guid.CreateVersion7();
        await index.UpsertAsync(
        [
            new KnowledgeChunk(removed, 0, 1, "hapus 1", North),
            new KnowledgeChunk(removed, 1, 2, "hapus 2", NorthEast),
            new KnowledgeChunk(kept, 0, 1, "tetap", North),
        ], Ct);

        await index.DeleteDocumentAsync(removed, Ct);

        Assert.Equal(kept, Assert.Single(await index.SearchAsync(North, 10, 0, Ct)).DocumentId);
    }

    [Fact]
    public async Task Deleting_a_document_without_chunks_is_harmless()
    {
        qdrant.SkipIfUnavailable();
        using var services = qdrant.BuildServices(NewCollectionName());

        await services.GetRequiredService<IKnowledgeIndex>().DeleteDocumentAsync(Guid.CreateVersion7(), Ct);
    }

    [Fact]
    public async Task Writing_no_chunks_is_harmless()
    {
        qdrant.SkipIfUnavailable();
        using var services = qdrant.BuildServices(NewCollectionName());

        await services.GetRequiredService<IKnowledgeIndex>().UpsertAsync([], Ct);
    }

    // --- Collection set-up ---

    [Fact]
    public async Task Chunks_written_before_a_restart_are_still_found_after_it()
    {
        qdrant.SkipIfUnavailable();
        var name = NewCollectionName();
        var document = Guid.CreateVersion7();
        using (var beforeRestart = qdrant.BuildServices(name))
        {
            await beforeRestart.GetRequiredService<IKnowledgeIndex>()
                .UpsertAsync([new KnowledgeChunk(document, 0, 1, "Tersimpan.", North)], Ct);
        }

        using var afterRestart = qdrant.BuildServices(name); // a new process finds the existing collection
        var hit = Assert.Single(await afterRestart.GetRequiredService<IKnowledgeIndex>().SearchAsync(North, 5, 0, Ct));

        Assert.Equal(document, hit.DocumentId);
    }

    [Fact]
    public async Task Collection_is_created_on_first_use_with_the_configured_size_and_cosine_distance()
    {
        qdrant.SkipIfUnavailable();
        var name = NewCollectionName();
        using var services = qdrant.BuildServices(name, vectorSize: 4);

        await services.GetRequiredService<IKnowledgeIndex>().SearchAsync(North, 1, 0, Ct);

        using var raw = RawClient();
        var info = await raw.GetCollectionInfoAsync(name, Ct);
        Assert.Equal(4UL, info.Config.Params.VectorsConfig.Params.Size);
        Assert.Equal(Qdrant.Client.Grpc.Distance.Cosine, info.Config.Params.VectorsConfig.Params.Distance);
        Assert.True(info.PayloadSchema.ContainsKey("document_id"), "document_id should be indexed for fast deletes.");
    }

    [Fact]
    public async Task Existing_collection_made_for_another_vector_size_is_reported_clearly()
    {
        qdrant.SkipIfUnavailable();
        var name = NewCollectionName();
        using (var first = qdrant.BuildServices(name, vectorSize: 4))
        {
            await first.GetRequiredService<IKnowledgeIndex>().SearchAsync(North, 1, 0, Ct);
        }

        using var second = qdrant.BuildServices(name, vectorSize: 8);
        var error = await Assert.ThrowsAsync<KnowledgeIndexException>(
            () => second.GetRequiredService<IKnowledgeIndex>().SearchAsync(new float[8], 1, 0, Ct));

        Assert.Contains("4", error.Message, StringComparison.Ordinal);
        Assert.Contains("8", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Vector_of_the_wrong_length_is_refused_before_it_reaches_qdrant()
    {
        qdrant.SkipIfUnavailable();
        using var services = qdrant.BuildServices(NewCollectionName(), vectorSize: 4);

        var error = await Assert.ThrowsAsync<KnowledgeIndexException>(() => services.GetRequiredService<IKnowledgeIndex>()
            .UpsertAsync([new KnowledgeChunk(Guid.CreateVersion7(), 0, 1, "x", new float[768])], Ct));

        Assert.Contains("768", error.Message, StringComparison.Ordinal);
    }

    // --- Failures ---

    [Fact]
    public async Task Wrong_api_key_is_reported_with_how_to_fix_it()
    {
        qdrant.SkipIfUnavailable();
        using var services = qdrant.BuildServices(NewCollectionName(), apiKey: "kunci-yang-salah");

        var error = await Assert.ThrowsAsync<KnowledgeIndexException>(
            () => services.GetRequiredService<IKnowledgeIndex>().SearchAsync(North, 1, 0, Ct));

        Assert.Contains("set-api-secrets", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Unreachable_qdrant_is_reported_as_not_reachable()
    {
        qdrant.SkipIfUnavailable();
        using var services = qdrant.BuildServices(NewCollectionName(), url: "http://127.0.0.1:1/");

        var error = await Assert.ThrowsAsync<KnowledgeIndexException>(
            () => services.GetRequiredService<IKnowledgeIndex>().SearchAsync(North, 1, 0, Ct));

        Assert.Contains("not reachable", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Cancellation_stays_a_cancellation_so_processing_can_resume_later()
    {
        qdrant.SkipIfUnavailable();
        using var services = qdrant.BuildServices(NewCollectionName());
        var index = services.GetRequiredService<IKnowledgeIndex>();
        await index.SearchAsync(North, 1, 0, Ct); // collection ready, so the cancelled call is the upsert itself
        using var cancelled = new CancellationTokenSource();
        await cancelled.CancelAsync();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(
            () => index.UpsertAsync([new KnowledgeChunk(Guid.CreateVersion7(), 0, 1, "x", North)], cancelled.Token));
    }

    private static string NewCollectionName() => $"test_{Guid.NewGuid():N}";

    private QdrantClient RawClient() => new(new Uri(qdrant.Url), qdrant.ApiKey);
}
