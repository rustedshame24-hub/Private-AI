using PrivateAI.Application.Knowledge;
using PrivateAI.Domain.Knowledge;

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
            new KnowledgeIndexHit(sop.Id, 3, 2, "Matikan heater sebelum ganti mold.", 0.82),
            new KnowledgeIndexHit(notes.Id, 0, null, "Mold line 2 diganti tiap Senin.", 0.71),
        ];

        var outcome = await SearchAsync("Bagaimana cara ganti mold?");

        KnowledgeSearchResult[] expected =
        [
            new(sop.Id, "sop-mold.pdf", 2, 3, "Matikan heater sebelum ganti mold.", 0.82),
            new(notes.Id, "catatan.md", null, 0, "Mold line 2 diganti tiap Senin.", 0.71),
        ];
        Assert.Equal(expected, Assert.IsType<KnowledgeSearchCompleted>(outcome).Results);
    }

    [Fact]
    public async Task Question_is_trimmed_embedded_as_a_query_and_searched_with_the_configured_settings()
    {
        await SearchAsync("  ganti mold  ");

        Assert.Equal(["ganti mold"], _embedder.Queries);
        var search = _index.LastSearch!.Value;
        Assert.Equal(FakeTextEmbedder.QueryVector.ToArray(), search.Vector.ToArray());
        Assert.Equal(_options.DefaultSearchResults, search.Limit);
        Assert.Equal(_options.MinRelevanceScore, search.MinScore);
    }

    [Fact]
    public async Task Caller_may_ask_for_a_different_number_of_results()
    {
        await SearchAsync("ganti mold", limit: 10);

        Assert.Equal(10, _index.LastSearch!.Value.Limit);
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
            new KnowledgeIndexHit(processing.Id, 0, 1, "setengah jadi", 0.9),
            new KnowledgeIndexHit(deletedId, 0, 1, "yatim", 0.85),
            new KnowledgeIndexHit(ready.Id, 0, 1, "siap dipakai", 0.8),
        ];

        var outcome = await SearchAsync("apa saja");

        var result = Assert.Single(Assert.IsType<KnowledgeSearchCompleted>(outcome).Results);
        Assert.Equal(ready.Id, result.DocumentId);
    }

    [Fact]
    public async Task Nothing_relevant_gives_an_empty_result()
    {
        var outcome = await SearchAsync("resep rendang");

        Assert.Empty(Assert.IsType<KnowledgeSearchCompleted>(outcome).Results);
    }

    // --- Invalid input ---

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public async Task Blank_question_is_rejected_without_calling_the_model(string? query)
    {
        var outcome = await SearchAsync(query);

        Assert.Equal("query", Assert.IsType<InvalidSearchInput>(outcome).Field);
        Assert.Empty(_embedder.Queries);
    }

    [Fact]
    public async Task Too_long_question_is_rejected()
    {
        var outcome = await SearchAsync(new string('a', 101));

        var invalid = Assert.IsType<InvalidSearchInput>(outcome);
        Assert.Equal("query", invalid.Field);
        Assert.Contains("100", invalid.Error, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(21)]
    public async Task Result_count_outside_the_allowed_range_is_rejected(int limit)
    {
        var outcome = await SearchAsync("ganti mold", limit);

        var invalid = Assert.IsType<InvalidSearchInput>(outcome);
        Assert.Equal("limit", invalid.Field);
        Assert.Contains("20", invalid.Error, StringComparison.Ordinal);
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

    private Task<SearchKnowledgeOutcome> SearchAsync(string? query, int? limit = null) =>
        new SearchKnowledgeHandler(_repository, _embedder, _index, _options)
            .SearchAsync(new SearchKnowledgeQuery(query, limit), Ct);
}
