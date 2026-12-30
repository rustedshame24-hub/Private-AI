using PrivateAI.Knowledge.Application;
using PrivateAI.Knowledge.Application.FindPassages;
using PrivateAI.Knowledge.Contracts;
using PrivateAI.UnitTests.Identity;

namespace PrivateAI.UnitTests.Application.Knowledge;

/// <summary>The search another module asks for: the same search, but a long message is cut instead of refused.</summary>
public sealed class FindPassagesHandlerTests
{
    private readonly InMemoryKnowledgeDocumentRepository _repository = new();
    private readonly FakeTextEmbedder _embedder = new();
    private readonly InMemoryKnowledgeIndex _index = new();
    private readonly KnowledgeOptions _options = new() { DefaultSearchResults = 3, MaxQueryLength = 10, MinRelevanceScore = 0.6 };

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Passages_of_ready_documents_are_returned_with_their_file_names()
    {
        var sop = TestDocuments.Ready("sop-mold.pdf");
        _repository.Seed(sop);
        _index.SearchHits = [TestChunks.Hit(sop.Id, 3, 2, "Matikan heater.", 0.82)];

        var passages = await FindAsync("ganti mold");

        Assert.Equal([new KnowledgeSearchResult(sop.Id, "sop-mold.pdf", 2, 3, "Matikan heater.", 0.82, "Matikan heater.", 1, sop.UploadedAt)], passages);
        Assert.Equal(9, _index.LastSearch!.Value.Limit); // three chunks for each passage
        Assert.Equal(0.6, _index.LastSearch!.Value.MinScore);
    }

    [Theory]
    [InlineData("  ganti mold  ", "ganti mold")]
    [InlineData("ganti mold line 2", "ganti mold")]
    public async Task The_message_is_trimmed_and_cut_to_the_longest_question(string message, string searched)
    {
        await FindAsync(message);

        Assert.Equal([searched], _embedder.Queries);
    }

    [Fact]
    public async Task A_blank_message_is_a_bug_of_the_caller()
    {
        await Assert.ThrowsAsync<ArgumentException>(() => FindAsync("  "));

        Assert.Empty(_embedder.Queries);
    }

    [Fact]
    public async Task A_follow_up_is_searched_after_the_question_it_goes_on_from()
    {
        var found = await SearchAsync(" yang baru? ", "cuti karyawan tetap berapa hari?");

        Assert.Equal("cuti karyawan tetap berapa hari? yang baru?", found.Question);
        Assert.Equal([found.Question], _embedder.Queries);
    }

    /// <summary>The search needs the beginning only; the model is asked the whole question.</summary>
    [Fact]
    public async Task A_long_message_is_cut_for_the_search_only()
    {
        var found = await SearchAsync("ganti mold line 2", "oli apa?");

        Assert.Equal("oli apa? ganti mold line 2", found.Question);
        Assert.Equal(["oli apa? ganti mold"], _embedder.Queries);
    }

    /// <summary>"M-05" in the text searched for would bring the passages about that machine back.</summary>
    [Fact]
    public async Task The_code_of_a_follow_up_takes_the_place_of_the_earlier_one()
    {
        var found = await SearchAsync("yang M-08?", "oli M-05 apa?");

        Assert.Equal("oli M-08 apa? yang M-08?", found.Question);
        Assert.Equal(["m-8", "~m-8"], _index.LastCodeSearch!.Value.Codes);
    }

    [Fact]
    public async Task A_follow_up_without_a_code_is_about_the_earlier_one()
    {
        await SearchAsync("kenapa?", "WO-2026-0134 selesai kapan?");

        Assert.Equal(["wo-2026-134", "~wo-2026-134"], _index.LastCodeSearch!.Value.Codes);
    }

    private async Task<IReadOnlyList<KnowledgeSearchResult>> FindAsync(string message) => (await SearchAsync(message)).Passages;

    private async Task<PassagesFound> SearchAsync(string message, string? goesOnFrom = null) =>
        await new FindPassagesHandler(new PassageSearch(_repository, _embedder, _index, TestUser.BuiltIn, _options), _options)
            .Handle(new FindPassagesQuery(message, goesOnFrom), Ct);
}
