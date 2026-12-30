using Microsoft.Extensions.DependencyInjection;
using PrivateAI.Knowledge.Application;
using PrivateAI.Knowledge.Contracts;
using PrivateAI.SharedKernel.Identity;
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
    private static readonly float[] NearEast = [0.1f, 0.9f, 0, 0];
    private static readonly float[] East = [0, 1, 0, 0];

    private static readonly TenantId Tenant = new(Guid.CreateVersion7());
    private static readonly UserId Owner = new(Guid.CreateVersion7());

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
            Chunk(sop, 0, 1, "Matikan heater.", North),
            Chunk(notes, 4, 2, "Hampir sama.", NorthEast),
            Chunk(sop, 1, 2, "Topik lain.", East),
        ], Ct);

        var hits = await index.SearchAsync(Tenant, North, limit: 2, minScore: 0, Ct);

        Assert.Equal(2, hits.Count);
        Assert.Equal((sop, 0, (int?)1, "Matikan heater."), (hits[0].DocumentId, hits[0].Content.Index, hits[0].Content.PageNumber, hits[0].Content.Text));
        Assert.Equal(1.0, hits[0].Score, precision: 3);
        Assert.Equal((notes, 4), (hits[1].DocumentId, hits[1].Content.Index));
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
            [Chunk(document, 0, 1, "Dekat.", NorthEast), Chunk(document, 1, 1, "Jauh.", East)], Ct);

        var hits = await index.SearchAsync(Tenant, North, limit: 10, minScore: 0.5, Ct);

        Assert.Equal("Dekat.", Assert.Single(hits).Content.Text);
    }

    [Fact]
    public async Task Chunk_without_page_number_comes_back_without_one()
    {
        qdrant.SkipIfUnavailable();
        using var services = qdrant.BuildServices(NewCollectionName());
        var index = await BuiltAsync(services);
        await index.UpsertAsync([Chunk(Guid.CreateVersion7(), 0, null, "# Catatan", North)], Ct);

        var hit = Assert.Single(await index.SearchAsync(Tenant, North, 5, 0, Ct));

        Assert.Null(hit.Content.PageNumber);
    }

    [Fact]
    public async Task Empty_index_finds_nothing()
    {
        qdrant.SkipIfUnavailable();
        using var services = qdrant.BuildServices(NewCollectionName());

        Assert.Empty(await (await BuiltAsync(services)).SearchAsync(Tenant, North, 5, 0, Ct));
    }

    /// <summary>One index holds the documents of every organisation, so the filter comes before the search, not after it.</summary>
    [Fact]
    public async Task Only_the_chunks_of_the_given_organisation_are_found()
    {
        qdrant.SkipIfUnavailable();
        using var services = qdrant.BuildServices(NewCollectionName());
        var index = await BuiltAsync(services);
        var theirs = Chunk(Guid.CreateVersion7(), 0, 1, "Milik organisasi lain.", North) with { TenantId = new TenantId(Guid.CreateVersion7()) };
        await index.UpsertAsync([theirs, Chunk(Guid.CreateVersion7(), 0, 1, "Milik kami.", NorthEast)], Ct);

        Assert.Equal("Milik kami.", Assert.Single(await index.SearchAsync(Tenant, North, limit: 1, 0, Ct)).Content.Text);
    }

    // --- Search on codes ---

    [Fact]
    public async Task Chunks_with_one_of_the_codes_are_found_closest_first_however_little_they_are_alike()
    {
        qdrant.SkipIfUnavailable();
        using var services = qdrant.BuildServices(NewCollectionName());
        var index = await BuiltAsync(services);
        var document = Guid.CreateVersion7();
        await index.UpsertAsync(
        [
            Chunk(document, 0, 1, "Mesin lain.", North, "m-8"),
            Chunk(document, 1, 1, "Tanpa kode.", North),
            Chunk(document, 2, 1, "Jauh.", East, "~m-5", "k-3"),
            Chunk(document, 3, 1, "Dekat.", NorthEast, "k-3", "m-5"),
        ], Ct);

        var hits = await index.SearchCodesAsync(Tenant, North, ["m-5", "~m-5"], limit: 10, Ct);

        Assert.Equal(["Dekat.", "Jauh."], hits.Select(hit => hit.Content.Text));
        Assert.Equal(0, hits[1].Score, precision: 3);
        Assert.Equal("Dekat.", Assert.Single(await index.SearchCodesAsync(Tenant, North, ["k-3"], limit: 1, Ct)).Content.Text);
        Assert.Empty(await index.SearchCodesAsync(Tenant, North, ["m-9"], limit: 10, Ct));
    }

    [Fact]
    public async Task Only_the_chunks_of_the_given_organisation_are_found_by_their_code()
    {
        qdrant.SkipIfUnavailable();
        using var services = qdrant.BuildServices(NewCollectionName());
        var index = await BuiltAsync(services);
        var theirs = Chunk(Guid.CreateVersion7(), 0, 1, "Milik organisasi lain.", North, "m-5") with { TenantId = new TenantId(Guid.CreateVersion7()) };
        await index.UpsertAsync([theirs, Chunk(Guid.CreateVersion7(), 0, 1, "Milik kami.", East, "m-5")], Ct);

        Assert.Equal("Milik kami.", Assert.Single(await index.SearchCodesAsync(Tenant, North, ["m-5"], limit: 10, Ct)).Content.Text);
    }

    // --- Search on words ---

    [Fact]
    public async Task Chunks_that_share_rare_words_are_found_with_their_similarity_in_meaning()
    {
        qdrant.SkipIfUnavailable();
        using var services = qdrant.BuildServices(NewCollectionName());
        var index = await BuiltAsync(services);
        var document = Guid.CreateVersion7();
        await index.UpsertAsync(
        [
            Chunk(document, 0, 1, "Pemasok resin, kontak: RATNA.", NorthEast),
            Chunk(document, 1, 1, "Ratna di sini soal lain.", NearEast),
            .. Enumerable.Range(2, 60).Select(number => Chunk(document, number, 1, $"Pemasok nomor {number}, kontak: Hendra.", North)),
        ], Ct);

        var hits = await index.SearchWordsAsync(Tenant, North, "ratna dari pemasok mana?", limit: 10, minScore: 0, Ct);

        // Every other chunk is closer, and shares only a word that is in all of them.
        Assert.Equal(["Pemasok resin, kontak: RATNA.", "Ratna di sini soal lain."], hits.Select(hit => hit.Content.Text));
        Assert.InRange(hits[0].Score, 0.98, 1);
        Assert.Equal(0, Assert.Single(await index.SearchWordsAsync(Tenant, North, "ratna dari pemasok mana?", limit: 10, minScore: 0.5, Ct)).Content.Index);
        Assert.Empty(await index.SearchWordsAsync(Tenant, North, "pemasok mana?", limit: 10, minScore: 0, Ct));
    }

    [Fact]
    public async Task Only_the_chunks_of_the_given_organisation_are_found_by_their_words()
    {
        qdrant.SkipIfUnavailable();
        using var services = qdrant.BuildServices(NewCollectionName());
        var index = await BuiltAsync(services);
        var theirs = Chunk(Guid.CreateVersion7(), 0, 1, "Ratna di organisasi lain.", North) with { TenantId = new TenantId(Guid.CreateVersion7()) };
        var others = Guid.CreateVersion7();
        await index.UpsertAsync(
        [
            theirs,
            Chunk(Guid.CreateVersion7(), 0, 1, "Ratna di sini.", NorthEast),
            .. Enumerable.Range(0, 60).Select(number => Chunk(others, number, 1, $"Pemasok nomor {number}.", North)),
        ], Ct);

        Assert.Equal("Ratna di sini.", Assert.Single(await index.SearchWordsAsync(Tenant, North, "Ratna", limit: 1, minScore: 0, Ct)).Content.Text);
    }

    [Fact]
    public async Task Chunks_are_read_back_by_their_place_with_heading_and_separator()
    {
        qdrant.SkipIfUnavailable();
        using var services = qdrant.BuildServices(NewCollectionName());
        var index = await BuiltAsync(services);
        var document = Guid.CreateVersion7();
        var first = new TextChunk(0, null, "SOP › Mold", "\n\n", "Satu.");
        var second = new TextChunk(1, 7, null, " ", "Dua.");
        await index.UpsertAsync([.. new[] { first, second }.Select(content => new KnowledgeChunk(Tenant, Owner, document, content, North, []))], Ct);

        var read = await index.ReadAsync([new(document, 0), new(document, 1), new(document, 2)], Ct);

        Assert.Equal(2, read.Count);
        Assert.Equal((first, second), (read[new(document, 0)], read[new(document, 1)]));
        Assert.Empty(await index.ReadAsync([], Ct));
    }

    // --- Writing and deleting ---

    [Fact]
    public async Task Writing_the_same_chunk_again_replaces_it_instead_of_adding_a_copy()
    {
        qdrant.SkipIfUnavailable();
        using var services = qdrant.BuildServices(NewCollectionName());
        var index = await BuiltAsync(services);
        var document = Guid.CreateVersion7();
        await index.UpsertAsync([Chunk(document, 0, 1, "Versi lama.", North)], Ct);

        await index.UpsertAsync([Chunk(document, 0, 1, "Versi baru.", North)], Ct);

        Assert.Equal("Versi baru.", Assert.Single(await index.SearchAsync(Tenant, North, 10, 0, Ct)).Content.Text);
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
            Chunk(removed, 0, 1, "hapus 1", North),
            Chunk(removed, 1, 2, "hapus 2", NorthEast),
            Chunk(kept, 0, 1, "tetap", North),
        ], Ct);

        await index.DeleteDocumentAsync(removed, Ct);

        Assert.Equal(kept, Assert.Single(await index.SearchAsync(Tenant, North, 10, 0, Ct)).DocumentId);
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
            await (await BuiltAsync(beforeRestart)).UpsertAsync([Chunk(document, 0, 1, "Tersimpan.", North)], Ct);
        }

        using var afterRestart = qdrant.BuildServices(name); // a new process finds the existing index
        var index = afterRestart.GetRequiredService<IKnowledgeIndex>();

        Assert.Equal(Recipe, await index.FindRecipeAsync(Ct));
        Assert.Equal(document, Assert.Single(await index.SearchAsync(Tenant, North, 5, 0, Ct)).DocumentId);
    }

    [Fact]
    public async Task Without_an_index_nothing_can_be_searched_or_stored_and_deleting_is_harmless()
    {
        qdrant.SkipIfUnavailable();
        using var services = qdrant.BuildServices(NewCollectionName());
        var index = services.GetRequiredService<IKnowledgeIndex>();

        Assert.Null(await index.FindRecipeAsync(Ct));
        await index.DeleteDocumentAsync(Guid.CreateVersion7(), Ct);
        var searching = await Assert.ThrowsAsync<KnowledgeIndexException>(() => index.SearchAsync(Tenant, North, 1, 0, Ct));
        var storing = await Assert.ThrowsAsync<KnowledgeIndexException>(
            () => index.UpsertAsync([Chunk(Guid.CreateVersion7(), 0, 1, "x", North)], Ct));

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
        await index.UpsertAsync([Chunk(document, 0, 1, "Potongan lama.", North)], Ct);
        var newRecipe = Recipe with { Passages = "smaller" };

        var build = await index.BeginBuildAsync(newRecipe, Ct);
        await build.UpsertAsync([Chunk(document, 0, 1, "Potongan baru.", North)], Ct);

        Assert.Equal("Potongan lama.", Assert.Single(await index.SearchAsync(Tenant, North, 5, 0, Ct)).Content.Text);
        Assert.Equal(Recipe, await index.FindRecipeAsync(Ct));
        Assert.Equal(2, (await CollectionsOfAsync(name)).Count);

        await build.FinishAsync(Ct);

        Assert.Equal("Potongan baru.", Assert.Single(await index.SearchAsync(Tenant, North, 5, 0, Ct)).Content.Text);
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
        Assert.True(info.PayloadSchema.ContainsKey("codes"), "codes should be indexed for fast searches on a code.");
    }

    /// <summary>After changing to a model with longer vectors, the index in use still takes the previous model's questions.</summary>
    [Fact]
    public async Task The_index_in_use_keeps_its_own_vector_size_while_one_of_another_size_is_built()
    {
        qdrant.SkipIfUnavailable();
        var name = NewCollectionName();
        using (var before = qdrant.BuildServices(name, vectorSize: 4))
        {
            await (await BuiltAsync(before)).UpsertAsync([Chunk(Guid.CreateVersion7(), 0, 1, "Lama.", North)], Ct);
        }

        using var after = qdrant.BuildServices(name, vectorSize: 8);
        var index = after.GetRequiredService<IKnowledgeIndex>();
        var build = await index.BeginBuildAsync(Recipe with { Embedding = new EmbeddingRecipe("longer", "", "") }, Ct);
        await build.UpsertAsync([Chunk(Guid.CreateVersion7(), 0, 1, "Baru.", new float[] { 1, 0, 0, 0, 0, 0, 0, 0 })], Ct);

        Assert.Equal("Lama.", Assert.Single(await index.SearchAsync(Tenant, North, 1, 0, Ct)).Content.Text);
        await build.FinishAsync(Ct);
        Assert.Equal("Baru.", Assert.Single(await index.SearchAsync(Tenant, new float[] { 1, 0, 0, 0, 0, 0, 0, 0 }, 1, 0, Ct)).Content.Text);
    }

    [Fact]
    public async Task Vector_of_the_wrong_length_is_refused_before_it_reaches_qdrant()
    {
        qdrant.SkipIfUnavailable();
        using var services = qdrant.BuildServices(NewCollectionName(), vectorSize: 4);
        var index = await BuiltAsync(services);

        var error = await Assert.ThrowsAsync<KnowledgeIndexException>(
            () => index.UpsertAsync([Chunk(Guid.CreateVersion7(), 0, 1, "x", new float[768])], Ct));

        Assert.Contains("768", error.Message, StringComparison.Ordinal);
    }

    // --- Failures ---

    [Fact]
    public async Task Wrong_api_key_is_reported_with_how_to_fix_it()
    {
        qdrant.SkipIfUnavailable();
        using var services = qdrant.BuildServices(NewCollectionName(), apiKey: "kunci-yang-salah");

        var error = await Assert.ThrowsAsync<KnowledgeIndexException>(
            () => services.GetRequiredService<IKnowledgeIndex>().SearchAsync(Tenant, North, 1, 0, Ct));

        Assert.Contains("set-api-secrets", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Unreachable_qdrant_is_reported_as_not_reachable()
    {
        qdrant.SkipIfUnavailable();
        using var services = qdrant.BuildServices(NewCollectionName(), url: "http://127.0.0.1:1/");

        var error = await Assert.ThrowsAsync<KnowledgeIndexException>(
            () => services.GetRequiredService<IKnowledgeIndex>().SearchAsync(Tenant, North, 1, 0, Ct));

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
            () => index.UpsertAsync([Chunk(Guid.CreateVersion7(), 0, 1, "x", North)], cancelled.Token));
    }

    /// <summary>Kept short: the configured name may have 40 characters at most.</summary>
    private static string NewCollectionName() => $"test_{Guid.NewGuid():N}";

    private static KnowledgeChunk Chunk(Guid documentId, int index, int? page, string text, float[] vector, params string[] codes) =>
        new(Tenant, Owner, documentId, new TextChunk(index, page, null, "\n\n", text), vector, codes);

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
