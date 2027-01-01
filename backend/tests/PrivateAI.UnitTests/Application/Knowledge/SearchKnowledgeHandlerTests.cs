using PrivateAI.Knowledge.Application;
using PrivateAI.Knowledge.Application.SearchKnowledge;
using PrivateAI.Knowledge.Contracts;
using PrivateAI.Knowledge.Domain;
using PrivateAI.SharedKernel.Search;
using PrivateAI.UnitTests.Identity;

namespace PrivateAI.UnitTests.Application.Knowledge;

public sealed class SearchKnowledgeHandlerTests
{
    private readonly InMemoryKnowledgeDocumentRepository _repository = new();
    private readonly FakeTextEmbedder _embedder = new();
    private readonly InMemoryKnowledgeIndex _index = new();
    private readonly KnowledgeOptions _options = new()
    {
        DefaultSearchResults = 4,
        MaxSearchResults = 20,
        MaxQueryLength = 100,
        MinRelevanceScore = 0.6,
    };

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    // --- Results ---

    [Fact]
    public async Task Search_returns_the_best_chunks_with_their_file_names_in_index_order()
    {
        var sop = Seed(TestDocuments.Ready("sop-mold.pdf"));
        var notes = Seed(TestDocuments.Ready("catatan.md"));
        _index.SearchHits =
        [
            TestChunks.Hit(sop.Id, 3, 2, "Matikan heater sebelum ganti mold.", 0.82),
            TestChunks.Hit(notes.Id, 0, null, "Mold line 2 diganti tiap Senin.", 0.71),
        ];

        var results = await SearchAsync("Bagaimana cara ganti mold?");

        KnowledgeSearchResult[] expected =
        [
            new(sop.Id, "sop-mold.pdf", 2, 3, "Matikan heater sebelum ganti mold.", 0.82, "Matikan heater sebelum ganti mold.", 1, sop.UploadedAt),
            new(notes.Id, "catatan.md", null, 0, "Mold line 2 diganti tiap Senin.", 0.71, "Mold line 2 diganti tiap Senin.", 1, notes.UploadedAt),
        ];
        Assert.Equal(expected, results);
    }

    [Fact]
    public async Task Question_is_trimmed_embedded_as_a_query_and_searched_with_the_configured_settings()
    {
        await SearchAsync("  ganti mold  ");

        Assert.Equal(["ganti mold"], _embedder.Queries);
        var search = _index.LastSearch!.Value;
        Assert.Equal(FakeTextEmbedder.QueryVector.ToArray(), search.Vector.ToArray());
        Assert.Equal(_options.DefaultSearchResults * 3, search.Limit); // three chunks for each passage
        Assert.Equal(_options.MinRelevanceScore, search.MinScore);
    }

    [Fact]
    public async Task Caller_may_ask_for_a_different_number_of_results()
    {
        await SearchAsync("ganti mold", limit: 10);

        Assert.Equal(30, _index.LastSearch!.Value.Limit);
    }

    [Fact]
    public async Task Chunks_of_documents_that_are_not_ready_are_left_out()
    {
        // Their chunks can be in the index while processing, after a failure, or right after a delete.
        var ready = Seed(TestDocuments.Ready("siap.pdf"));
        var processing = Seed(TestDocuments.Upload("diproses.pdf"));
        var deletedId = Guid.CreateVersion7();
        _index.SearchHits =
        [
            TestChunks.Hit(processing.Id, 0, 1, "setengah jadi", 0.9),
            TestChunks.Hit(deletedId, 0, 1, "yatim", 0.85),
            TestChunks.Hit(ready.Id, 0, 1, "siap dipakai", 0.8),
        ];

        var results = await SearchAsync("apa saja");

        var result = Assert.Single(results);
        Assert.Equal(ready.Id, result.DocumentId);
    }

    [Fact]
    public async Task Nothing_relevant_gives_an_empty_result()
    {
        var results = await SearchAsync("resep rendang");

        Assert.Empty(results);
    }

    // --- The index in use ---

    /// <summary>While a new index is being built for another model, the old one still holds the old model's vectors.</summary>
    [Fact]
    public async Task Question_is_embedded_the_way_the_index_in_use_was_built()
    {
        var old = new EmbeddingRecipe("previous-model", "passage: ", "query: ");
        _index.Recipe = InMemoryKnowledgeIndex.CurrentRecipe with { Embedding = old };

        await SearchAsync("ganti mold");

        Assert.Equal([old], _embedder.QueryRecipes);
    }

    [Fact]
    public async Task Without_an_index_the_caller_is_told_that_it_is_being_prepared()
    {
        _index.Recipe = null;

        var error = await Assert.ThrowsAsync<SearchIndexException>(() => SearchAsync("ganti mold"));

        Assert.Equal(SearchIndexError.Preparing, error.Error);
        Assert.Empty(_embedder.Queries);
    }

    // --- Outages ---

    [Fact]
    public async Task Embedding_model_outage_is_passed_on_to_the_caller()
    {
        _embedder.QueryFailure = new EmbeddingModelException(EmbeddingModelError.Unavailable, "Ollama is not reachable.");

        await Assert.ThrowsAsync<EmbeddingModelException>(() => SearchAsync("ganti mold"));
    }

    private KnowledgeDocument Seed(KnowledgeDocument document)
    {
        _repository.Seed(document);
        return document;
    }

    private async Task<IReadOnlyList<KnowledgeSearchResult>> SearchAsync(string query, int? limit = null)
    {
        var handler = new SearchKnowledgeHandler(new PassageSearch(_repository, _embedder, _index, TestUser.BuiltIn, _options), _options);
        return (await handler.Handle(new SearchKnowledgeQuery(query, limit), Ct)).Value;
    }
}
