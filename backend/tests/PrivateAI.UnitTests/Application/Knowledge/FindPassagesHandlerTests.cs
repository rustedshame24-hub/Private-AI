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

        Assert.Equal([new KnowledgeSearchResult(sop.Id, "sop-mold.pdf", 2, 3, "Matikan heater.", 0.82, "Matikan heater.")], passages);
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

    private async Task<IReadOnlyList<KnowledgeSearchResult>> FindAsync(string message) =>
        await new FindPassagesHandler(new PassageSearch(_repository, _embedder, _index, TestUser.BuiltIn, _options), _options)
            .Handle(new FindPassagesQuery(message), Ct);
}
