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
    public async Task A_passage_says_which_version_of_the_document_it_is_from()
    {
        var older = TestDocuments.Ready("sop.md");
        var newer = TestDocuments.NewVersionOf(older, "sop.md");
        newer.MarkReady(1, newer.UploadedAt);
        _repository.Seed(newer);
        _index.SearchHits = [TestChunks.Hit(newer.Id, 0, 1, "Yang baru.", 0.8)];
        _index.Seed(TestChunks.Of(newer, 0, 1, "Yang baru."));

        var passage = Assert.Single(await FindAsync());

        Assert.Equal((2, newer.UploadedAt), (passage.Version, passage.UploadedAt));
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

    // --- Codes ---

    /// <summary>"M-05" and "M-08" have nearly the same vector, so the closest passage is often about the other machine.</summary>
    [Fact]
    public async Task Passages_that_mention_the_code_come_before_closer_ones_that_do_not()
    {
        var m08 = Seed("m-08.md", Chunk(0, "Oli M-08 diganti setiap 2.000 jam."));
        var m05 = Seed("m-05.md", Chunk(0, "Oli M-05 diganti setiap 4.000 jam."));
        FoundWithCode((m05, 0, 0.42));
        Found((m08, 0, 0.42), (m05, 0, 0.42));

        Assert.Equal([m05, m08], (await FindAsync("oli M-05 diganti tiap berapa jam?")).Select(passage => passage.DocumentId));
        Assert.Equal(["m-5", "~m-5"], _index.LastCodeSearch!.Value.Codes);
        Assert.Equal(FakeTextEmbedder.QueryVector, _index.LastCodeSearch.Value.Vector);
        Assert.Equal(_index.LastSearch!.Value.Limit, _index.LastCodeSearch.Value.Limit);
    }

    [Fact]
    public async Task A_code_that_no_document_mentions_finds_nothing_even_when_something_is_close()
    {
        var m08 = Seed("m-08.md", Chunk(0, "Oli M-08 diganti setiap 2.000 jam."));
        Found((m08, 0, 0.9));

        var found = await SearchAsync("oli M-99 diganti tiap berapa jam?");

        Assert.Empty(found.Passages);
        Assert.Equal(["M-99"], found.MissingCodes);
    }

    /// <summary>Nothing is close, and whether the code exists is not known.</summary>
    [Fact]
    public async Task Only_a_code_that_was_looked_for_is_called_missing()
    {
        Seed("m-05.md", Chunk(0, "Oli M-05 diganti setiap 4.000 jam."));

        Assert.Empty((await SearchAsync("oli diganti tiap berapa jam?")).MissingCodes);

        _index.Recipe = InMemoryKnowledgeIndex.CurrentRecipe with { Schema = 2 };

        Assert.Empty((await SearchAsync("oli M-05 diganti tiap berapa jam?")).MissingCodes);
    }

    [Fact]
    public async Task A_code_only_mentioned_in_a_document_that_is_no_longer_in_force_counts_as_not_mentioned()
    {
        var m08 = Seed("m-08.md", Chunk(0, "Oli M-08 diganti setiap 2.000 jam."));
        Found((m08, 0, 0.9));
        _index.CodeHits = [TestChunks.Hit(Guid.CreateVersion7(), 0, 1, "Oli M-05 diganti setiap 4.000 jam.", 0.8)];

        Assert.Empty(await FindAsync("oli M-05 diganti tiap berapa jam?"));
    }

    /// <summary>"M 08" is written like "jam 15", so when no document has it, that proves nothing.</summary>
    [Fact]
    public async Task What_may_not_be_a_code_only_puts_the_passages_that_have_it_first()
    {
        var m05 = Seed("m-05.md", Chunk(0, "Oli M-05 diganti setiap 4.000 jam."));
        var m08 = Seed("m-08.md", Chunk(0, "Oli M-08 diganti setiap 2.000 jam."));
        Found((m05, 0, 0.7), (m08, 0, 0.6));

        Assert.Equal([m05, m08], (await FindAsync("oli M 08 apa?")).Select(passage => passage.DocumentId));

        FoundWithCode((m08, 0, 0.6));

        Assert.Equal([m08, m05], (await FindAsync("oli M 08 apa?")).Select(passage => passage.DocumentId));
    }

    [Fact]
    public async Task Without_a_code_in_the_question_only_the_closest_chunks_are_looked_for()
    {
        await FindAsync("cara ganti mold?");

        Assert.Equal(["search", "search words"], _index.Calls);
    }

    /// <summary>"Cara ganti mold di M-05" is answered by the instructions for any machine, which do not name it.</summary>
    [Fact]
    public async Task The_closest_passage_keeps_a_place_when_many_others_have_the_code()
    {
        var logs = Seed("log.md", [.. Enumerable.Range(0, 5).Select(index => Chunk(index, $"M-05 dicek, minggu {index}.", heading: $"Minggu {index}"))]);
        var sop = Seed("ganti-mold.md", Chunk(0, "Matikan heater, lalu lepas mold."));
        FoundWithCode((logs, 0, 0.5), (logs, 1, 0.5), (logs, 2, 0.4), (logs, 3, 0.4), (logs, 4, 0.3));
        Found((sop, 0, 0.8), (logs, 0, 0.5), (logs, 1, 0.5));

        Assert.Equal([logs, logs, logs, sop], (await FindAsync("cara ganti mold di M-05?")).Select(passage => passage.DocumentId));
        Assert.Equal([logs], (await FindAsync("cara ganti mold di M-05?", limit: 1)).Select(passage => passage.DocumentId));
    }

    [Fact]
    public async Task Passages_with_the_code_fill_every_place_when_they_are_also_the_closest()
    {
        var logs = Seed("log.md", [.. Enumerable.Range(0, 4).Select(index => Chunk(index, $"M-05 dicek, minggu {index}.", heading: $"Minggu {index}"))]);
        var sop = Seed("ganti-mold.md", Chunk(0, "Matikan heater, lalu lepas mold."));
        FoundWithCode((logs, 0, 0.9), (logs, 1, 0.5), (logs, 2, 0.4), (logs, 3, 0.4));
        Found((logs, 0, 0.9), (sop, 0, 0.8));

        Assert.All(await FindAsync("kapan M-05 dicek?"), passage => Assert.Equal(logs, passage.DocumentId));
    }

    // --- Words ---

    /// <summary>Measured: letting the words change the order put questions asked in other words lower.</summary>
    [Fact]
    public async Task Passages_that_only_share_words_come_after_the_closest_ones_and_none_is_given_twice()
    {
        var first = Seed("satu.md", Chunk(0, "Paling mirip."));
        var second = Seed("dua.md", Chunk(0, "Cukup mirip."));
        var name = Seed("pemasok.md", Chunk(0, "Kontak bagian penjualan: Ratna."));
        Found((first, 0, 0.7), (second, 0, 0.6));
        FoundWithWords((second, 0, 0.6), (name, 0, 0.46));

        Assert.Equal([first, second, name], (await FindAsync("Ratna dari pemasok mana?")).Select(passage => passage.DocumentId));
        Assert.Equal([first, second], (await FindAsync("Ratna dari pemasok mana?", limit: 2)).Select(passage => passage.DocumentId));
        Assert.Equal(("Ratna dari pemasok mana?", 6, _options.MinWordMatchScore), _index.LastWordSearch);
    }

    [Fact]
    public async Task A_code_that_no_document_mentions_is_not_made_up_for_by_other_words()
    {
        var m08 = Seed("m-08.md", Chunk(0, "Oli M-08 diganti setiap 2.000 jam."));
        FoundWithWords((m08, 0, 0.49));

        Assert.Empty(await FindAsync("oli M-99 diganti tiap berapa jam?"));
    }

    [Fact]
    public async Task The_search_on_words_can_be_turned_off()
    {
        _options.WordSearch = false;

        await FindAsync("Ratna dari pemasok mana?");

        Assert.Equal(["search"], _index.Calls);
    }

    /// <summary>
    /// After an update the older index answers until the new one is finished. Asked for what it does not have, Qdrant refuses
    /// the words, and finds no code at all.
    /// </summary>
    [Theory]
    [InlineData(2, false)]
    [InlineData(3, true)]
    public async Task An_older_index_is_only_asked_for_what_it_has(int schema, bool hasCodes)
    {
        var sop = Seed("mesin.md", Chunk(0, "Tekanan injeksi M-05 1.450 bar."));
        Found((sop, 0, 0.8));
        _index.CodeHits = _index.SearchHits;
        _index.Recipe = InMemoryKnowledgeIndex.CurrentRecipe with { Schema = schema };

        var passage = Assert.Single(await FindAsync("tekanan injeksi M-05 berapa ?"));

        Assert.Equal(sop, passage.DocumentId);
        Assert.Equal(hasCodes, _index.LastCodeSearch is not null);
        Assert.Null(_index.LastWordSearch);
    }

    [Fact]
    public async Task A_code_is_not_called_missing_by_an_index_without_codes()
    {
        var sop = Seed("mesin.md", Chunk(0, "Tekanan injeksi 1.450 bar."));
        Found((sop, 0, 0.8));
        _index.Recipe = InMemoryKnowledgeIndex.CurrentRecipe with { Schema = 2 };

        Assert.Single(await FindAsync("tekanan injeksi M-05 berapa ?"));
    }

    [Fact]
    public async Task A_chunk_found_both_ways_is_given_once()
    {
        var m05 = Seed("m-05.md", Chunk(0, "Oli M-05 diganti setiap 4.000 jam."));
        FoundWithCode((m05, 0, 0.7));
        Found((m05, 0, 0.7));

        Assert.Single(await FindAsync("oli M-05 diganti tiap berapa jam?"));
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

    private void Found(params (Guid Document, int Index, double Score)[] hits) => _index.SearchHits = HitsOf(hits);

    private void FoundWithCode(params (Guid Document, int Index, double Score)[] hits) => _index.CodeHits = HitsOf(hits);

    private void FoundWithWords(params (Guid Document, int Index, double Score)[] hits) => _index.WordHits = HitsOf(hits);

    private IReadOnlyList<KnowledgeIndexHit> HitsOf((Guid Document, int Index, double Score)[] hits) =>
    [
        .. hits.Select(hit => new KnowledgeIndexHit(
            hit.Document, _index.Chunks.Single(chunk => chunk.DocumentId == hit.Document && chunk.Content.Index == hit.Index).Content, hit.Score)),
    ];

    private async Task<IReadOnlyList<KnowledgeSearchResult>> FindAsync(string question = "ganti mold", int limit = 4) =>
        (await SearchAsync(question, limit)).Passages;

    private Task<PassageSearchResult> SearchAsync(string question, int limit = 4) =>
        new PassageSearch(_repository, new FakeTextEmbedder(), _index, _user, _options).FindAsync(question, limit, Ct);
}
