using Microsoft.Extensions.DependencyInjection;
using PrivateAI.Knowledge.Application;
using PrivateAI.Knowledge.Contracts;
using PrivateAI.TestSupport;
using Qdrant.Client;
using Qdrant.Client.Grpc;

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

    private static readonly IndexRecipe Recipe = new(IndexRecipe.CurrentSchema, new EmbeddingRecipe("four-numbers", "", "tanya: "), "one per page");

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    // --- Search ---

    [Fact]
    public async Task Search_returns_the_closest_chunks_first_with_everything_needed_to_cite_them()
    {
        qdrant.SkipIfUnavailable();
        using var services = qdrant.BuildServices(NewCollectionName());
        var index = await BuiltAsync(services);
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
        var index = await BuiltAsync(services);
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
        var index = await BuiltAsync(services);
        await index.UpsertAsync([new KnowledgeChunk(Guid.CreateVersion7(), 0, null, "# Catatan", North)], Ct);

        var hit = Assert.Single(await index.SearchAsync(North, 5, 0, Ct));

        Assert.Null(hit.PageNumber);
    }

    [Fact]
    public async Task Empty_index_finds_nothing()
    {
        qdrant.SkipIfUnavailable();
        using var services = qdrant.BuildServices(NewCollectionName());

        Assert.Empty(await (await BuiltAsync(services)).SearchAsync(North, 5, 0, Ct));
    }

    // --- Writing and deleting ---

    [Fact]
    public async Task Writing_the_same_chunk_again_replaces_it_instead_of_adding_a_copy()
    {
        qdrant.SkipIfUnavailable();
        using var services = qdrant.BuildServices(NewCollectionName());
        var index = await BuiltAsync(services);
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
        var index = await BuiltAsync(services);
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

        await (await BuiltAsync(services)).DeleteDocumentAsync(Guid.CreateVersion7(), Ct);
    }

    [Fact]
    public async Task Writing_no_chunks_is_harmless()
    {
        qdrant.SkipIfUnavailable();
        using var services = qdrant.BuildServices(NewCollectionName());

        await (await BuiltAsync(services)).UpsertAsync([], Ct);
    }

    // --- Building an index ---

    [Fact]
    public async Task Chunks_and_recipe_written_before_a_restart_are_still_found_after_it()
    {
        qdrant.SkipIfUnavailable();
        var name = NewCollectionName();
        var document = Guid.CreateVersion7();
        using (var beforeRestart = qdrant.BuildServices(name))
        {
            await (await BuiltAsync(beforeRestart)).UpsertAsync([new KnowledgeChunk(document, 0, 1, "Tersimpan.", North)], Ct);
        }

        using var afterRestart = qdrant.BuildServices(name); // a new process finds the existing index
        var index = afterRestart.GetRequiredService<IKnowledgeIndex>();

        Assert.Equal(Recipe, await index.FindRecipeAsync(Ct));
        Assert.Equal(document, Assert.Single(await index.SearchAsync(North, 5, 0, Ct)).DocumentId);
    }

    [Fact]
    public async Task Without_an_index_nothing_can_be_searched_or_stored_and_deleting_is_harmless()
    {
        qdrant.SkipIfUnavailable();
        using var services = qdrant.BuildServices(NewCollectionName());
        var index = services.GetRequiredService<IKnowledgeIndex>();

        Assert.Null(await index.FindRecipeAsync(Ct));
        await index.DeleteDocumentAsync(Guid.CreateVersion7(), Ct);
        var searching = await Assert.ThrowsAsync<KnowledgeIndexException>(() => index.SearchAsync(North, 1, 0, Ct));
        var storing = await Assert.ThrowsAsync<KnowledgeIndexException>(
            () => index.UpsertAsync([new KnowledgeChunk(Guid.CreateVersion7(), 0, 1, "x", North)], Ct));

        Assert.Equal((KnowledgeIndexError.Preparing, KnowledgeIndexError.Preparing), (searching.Error, storing.Error));
    }

    [Fact]
    public async Task The_index_in_use_answers_until_the_new_one_is_finished_and_is_then_removed()
    {
        qdrant.SkipIfUnavailable();
        var name = NewCollectionName();
        using var services = qdrant.BuildServices(name);
        var index = await BuiltAsync(services);
        var document = Guid.CreateVersion7();
        await index.UpsertAsync([new KnowledgeChunk(document, 0, 1, "Potongan lama.", North)], Ct);
        var newRecipe = Recipe with { Passages = "smaller" };

        var build = await index.BeginBuildAsync(newRecipe, Ct);
        await build.UpsertAsync([new KnowledgeChunk(document, 0, 1, "Potongan baru.", North)], Ct);

        Assert.Equal("Potongan lama.", Assert.Single(await index.SearchAsync(North, 5, 0, Ct)).Text);
        Assert.Equal(Recipe, await index.FindRecipeAsync(Ct));
        Assert.Equal(2, (await CollectionsOfAsync(name)).Count);

        await build.FinishAsync(Ct);

        Assert.Equal("Potongan baru.", Assert.Single(await index.SearchAsync(North, 5, 0, Ct)).Text);
        Assert.Equal(newRecipe, await index.FindRecipeAsync(Ct));
        Assert.Single(await CollectionsOfAsync(name));
    }

    [Fact]
    public async Task A_build_that_was_interrupted_is_removed_by_the_next_one()
    {
        qdrant.SkipIfUnavailable();
        var name = NewCollectionName();
        using var services = qdrant.BuildServices(name);
        var index = await BuiltAsync(services);
        await index.BeginBuildAsync(Recipe with { Passages = "interrupted" }, Ct);

        await index.BeginBuildAsync(Recipe with { Passages = "next" }, Ct);

        Assert.Equal(2, (await CollectionsOfAsync(name)).Count); // the one in use and the new one
        Assert.Equal(Recipe, await index.FindRecipeAsync(Ct));
    }

    /// <summary>Before R3 there was one collection with the configured name and no recipe.</summary>
    [Fact]
    public async Task The_index_from_before_recipes_is_not_used_and_goes_when_a_new_one_is_finished()
    {
        qdrant.SkipIfUnavailable();
        var name = NewCollectionName();
        var neighbour = $"{name}_backup";
        using var raw = RawClient();
        await raw.CreateCollectionAsync(name, new VectorParams { Size = 4, Distance = Distance.Cosine }, cancellationToken: Ct);
        await raw.CreateCollectionAsync(neighbour, new VectorParams { Size = 4, Distance = Distance.Cosine }, cancellationToken: Ct);
        using var services = qdrant.BuildServices(name);
        var index = services.GetRequiredService<IKnowledgeIndex>();

        Assert.Null(await index.FindRecipeAsync(Ct));
        var build = await index.BeginBuildAsync(Recipe, Ct);
        Assert.Contains(name, await CollectionsOfAsync(name));
        await build.FinishAsync(Ct);

        var left = await CollectionsOfAsync(name);
        Assert.DoesNotContain(name, left);
        Assert.Contains(neighbour, left); // not one of ours: only the exact names this application gives are removed
    }

    [Fact]
    public async Task A_new_index_has_the_configured_size_and_cosine_distance()
    {
        qdrant.SkipIfUnavailable();
        var name = NewCollectionName();
        using var services = qdrant.BuildServices(name, vectorSize: 4);
        await BuiltAsync(services);

        using var raw = RawClient();
        var info = await raw.GetCollectionInfoAsync(Assert.Single(await CollectionsOfAsync(name)), Ct);

        Assert.Equal(4UL, info.Config.Params.VectorsConfig.Params.Size);
        Assert.Equal(Distance.Cosine, info.Config.Params.VectorsConfig.Params.Distance);
        Assert.True(info.PayloadSchema.ContainsKey("document_id"), "document_id should be indexed for fast deletes.");
    }

    /// <summary>After changing to a model with longer vectors, the index in use still takes the previous model's questions.</summary>
    [Fact]
    public async Task The_index_in_use_keeps_its_own_vector_size_while_one_of_another_size_is_built()
    {
        qdrant.SkipIfUnavailable();
        var name = NewCollectionName();
        using (var before = qdrant.BuildServices(name, vectorSize: 4))
        {
            await (await BuiltAsync(before)).UpsertAsync([new KnowledgeChunk(Guid.CreateVersion7(), 0, 1, "Lama.", North)], Ct);
        }

        using var after = qdrant.BuildServices(name, vectorSize: 8);
        var index = after.GetRequiredService<IKnowledgeIndex>();
        var build = await index.BeginBuildAsync(Recipe with { Embedding = new EmbeddingRecipe("longer", "", "") }, Ct);
        await build.UpsertAsync([new KnowledgeChunk(Guid.CreateVersion7(), 0, 1, "Baru.", new float[] { 1, 0, 0, 0, 0, 0, 0, 0 })], Ct);

        Assert.Equal("Lama.", Assert.Single(await index.SearchAsync(North, 1, 0, Ct)).Text);
        await build.FinishAsync(Ct);
        Assert.Equal("Baru.", Assert.Single(await index.SearchAsync(new float[] { 1, 0, 0, 0, 0, 0, 0, 0 }, 1, 0, Ct)).Text);
    }

    [Fact]
    public async Task Vector_of_the_wrong_length_is_refused_before_it_reaches_qdrant()
    {
        qdrant.SkipIfUnavailable();
        using var services = qdrant.BuildServices(NewCollectionName(), vectorSize: 4);
        var index = await BuiltAsync(services);

        var error = await Assert.ThrowsAsync<KnowledgeIndexException>(
            () => index.UpsertAsync([new KnowledgeChunk(Guid.CreateVersion7(), 0, 1, "x", new float[768])], Ct));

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
        var index = await BuiltAsync(services);
        using var cancelled = new CancellationTokenSource();
        await cancelled.CancelAsync();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(
            () => index.UpsertAsync([new KnowledgeChunk(Guid.CreateVersion7(), 0, 1, "x", North)], cancelled.Token));
    }

    /// <summary>Kept short: the configured name may have 40 characters at most.</summary>
    private static string NewCollectionName() => $"test_{Guid.NewGuid():N}";

    /// <summary>An empty index in use, as the API makes when it starts for the first time.</summary>
    private static async Task<IKnowledgeIndex> BuiltAsync(ServiceProvider services)
    {
        var index = services.GetRequiredService<IKnowledgeIndex>();
        await (await index.BeginBuildAsync(Recipe, Ct)).FinishAsync(Ct);
        return index;
    }

    private async Task<IReadOnlyList<string>> CollectionsOfAsync(string name)
    {
        using var raw = RawClient();
        return [.. (await raw.ListCollectionsAsync(Ct)).Where(collection => collection.StartsWith(name, StringComparison.Ordinal))];
    }

    private QdrantClient RawClient() => new(new Uri(qdrant.Url), qdrant.ApiKey);
}
