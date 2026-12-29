using PrivateAI.Knowledge.Application;
using PrivateAI.Knowledge.Contracts;
using PrivateAI.Knowledge.Domain;
using PrivateAI.UnitTests.Identity;

namespace PrivateAI.UnitTests.Application.Knowledge;

/// <summary>
/// What is found is a small chunk; what the model reads is that chunk with its neighbours. The neighbours come from the same
/// heading and page, and no text is given twice.
/// </summary>
public sealed class PassageSearchTests
{
    private readonly InMemoryKnowledgeDocumentRepository _repository = new();
    private readonly InMemoryKnowledgeIndex _index = new();
    private readonly KnowledgeOptions _options = new() { MaxPassageCharacters = 200, DefaultSearchResults = 4 };
    private readonly TestUser _user = TestUser.New();

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task A_passage_is_the_chunk_with_the_text_around_it()
    {
        var sop = Seed("sop.md", Chunk(0, "Sebelumnya."), Chunk(1, "Yang cocok."), Chunk(2, "Sesudahnya.", separator: " "));
        Found((sop, 1, 0.8));

        var passage = Assert.Single(await FindAsync());

        Assert.Equal("Sebelumnya.\n\nYang cocok. Sesudahnya.", passage.Text);
        Assert.Equal((sop, "sop.md", 1, 0.8), (passage.DocumentId, passage.FileName, passage.ChunkIndex, passage.Score));
        Assert.Equal("Yang cocok.", passage.Match);
    }

    [Fact]
    public async Task The_heading_stands_above_the_passage_once()
    {
        var sop = Seed("sop.md", Chunk(0, "Satu.", heading: "SOP › Mold"), Chunk(1, "Dua.", heading: "SOP › Mold"));
        Found((sop, 1, 0.8));

        var passage = Assert.Single(await FindAsync());

        Assert.Equal("SOP › Mold\n\nSatu.\n\nDua.", passage.Text);
        Assert.Equal("SOP › Mold\n\nDua.", passage.Match);
    }

    [Fact]
    public async Task Neighbours_under_another_heading_or_on_another_page_are_left_out()
    {
        var headings = Seed("sop.md", Chunk(0, "Mold.", heading: "Mold"), Chunk(1, "Cuti.", heading: "Cuti"), Chunk(2, "Api.", heading: "Kebakaran"));
        var pages = Seed("sop.pdf", Chunk(0, "Satu.", page: 1), Chunk(1, "Dua.", page: 2), Chunk(2, "Tiga.", page: 3));
        Found((headings, 1, 0.8), (pages, 1, 0.7));

        Assert.Equal(["Cuti\n\nCuti.", "Dua."], (await FindAsync()).Select(passage => passage.Text));
    }

    [Fact]
    public async Task A_passage_grows_on_both_sides_until_the_next_neighbour_does_not_fit()
    {
        var texts = Enumerable.Range(0, 9).Select(index => $"{index}{new string('x', 38)}.").ToArray(); // 40 characters each
        var sop = Seed("sop.txt", [.. texts.Select((text, index) => Chunk(index, text))]);
        Found((sop, 4, 0.8));

        var passage = Assert.Single(await FindAsync());

        Assert.Equal(string.Join("\n\n", texts[3..6].Prepend(texts[2])), passage.Text); // 4 x 40 and 3 blank lines; a fifth is too much
        Assert.InRange(passage.Text.Length, 1, _options.MaxPassageCharacters);
    }

    [Fact]
    public async Task A_chunk_already_in_a_better_passage_is_not_given_again()
    {
        var sop = Seed("sop.md", Chunk(0, "Satu."), Chunk(1, "Dua."), Chunk(2, "Tiga."));
        Found((sop, 1, 0.8), (sop, 2, 0.7), (sop, 0, 0.6));

        Assert.Equal("Satu.\n\nDua.\n\nTiga.", Assert.Single(await FindAsync()).Text);
    }

    [Fact]
    public async Task Passages_that_would_overlap_share_the_text_between_them()
    {
        var texts = Enumerable.Range(0, 9).Select(index => $"{index}{new string('x', 48)}.").ToArray(); // 50 characters each
        var sop = Seed("sop.txt", [.. texts.Select((text, index) => Chunk(index, text))]);
        Found((sop, 2, 0.8), (sop, 5, 0.7));

        var passages = await FindAsync();

        Assert.Equal(2, passages.Count);
        Assert.All(texts, text => Assert.InRange(passages.Count(passage => passage.Text.Contains(text, StringComparison.Ordinal)), 0, 1));
    }

    /// <summary>Four hits in one section are one passage, which would leave the model with one source.</summary>
    [Fact]
    public async Task More_chunks_are_looked_for_than_passages_are_returned()
    {
        var first = Seed("satu.md", Chunk(0, "Satu."), Chunk(1, "Dua."), Chunk(2, "Tiga."));
        var second = Seed("dua.md", Chunk(0, "Empat."));
        var third = Seed("tiga.md", Chunk(0, "Lima."));
        Found((first, 0, 0.9), (first, 1, 0.8), (first, 2, 0.7), (second, 0, 0.6), (third, 0, 0.5));

        var passages = await FindAsync(limit: 2);

        Assert.Equal([first, second], passages.Select(passage => passage.DocumentId));
        Assert.True(_index.LastSearch!.Value.Limit > 2);
    }

    [Fact]
    public async Task Only_the_chunks_of_the_users_organisation_are_searched()
    {
        await FindAsync();

        Assert.Equal(_user.TenantId, _index.LastTenant);
    }

    private static TextChunk Chunk(int index, string text, string? heading = null, int? page = null, string separator = "\n\n") =>
        new(index, page, heading, separator, text);

    private Guid Seed(string fileName, params TextChunk[] chunks)
    {
        var document = TestDocuments.UploadedBy(_user, fileName);
        document.MarkReady(chunks.Length, document.UploadedAt);
        _repository.Seed(document);
        _index.Seed([.. chunks.Select(chunk => TestChunks.Of(document, chunk))]);
        return document.Id;
    }

    private void Found(params (Guid Document, int Index, double Score)[] hits) =>
        _index.SearchHits =
        [
            .. hits.Select(hit => new KnowledgeIndexHit(
                hit.Document, _index.Chunks.Single(chunk => chunk.DocumentId == hit.Document && chunk.Content.Index == hit.Index).Content, hit.Score)),
        ];

    private Task<IReadOnlyList<KnowledgeSearchResult>> FindAsync(int limit = 4) =>
        new PassageSearch(_repository, new FakeTextEmbedder(), _index, _user, _options).FindAsync("ganti mold", limit, Ct);
}
