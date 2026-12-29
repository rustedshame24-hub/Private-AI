using PrivateAI.Knowledge.Application;
using PrivateAI.Knowledge.Application.BuildIndex;
using PrivateAI.Knowledge.Contracts;
using PrivateAI.Knowledge.Domain;
using PrivateAI.SharedKernel.Chat;
using PrivateAI.UnitTests.Identity;

namespace PrivateAI.UnitTests.Application.Knowledge;

public sealed class BuildIndexHandlerTests
{
    private static readonly float[] OldVector = [1f];

    private readonly InMemoryKnowledgeDocumentRepository _repository = new();
    private readonly FakeTextEmbedder _embedder = new();
    private readonly InMemoryKnowledgeIndex _index = new() { Recipe = null };
    private readonly IndexProgress _progress = new();

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static IndexRecipe Wanted => InMemoryKnowledgeIndex.CurrentRecipe;

    [Fact]
    public async Task An_index_built_with_the_same_settings_is_left_alone()
    {
        _index.Recipe = Wanted;
        _repository.Seed(TestDocuments.Ready("sop.pdf"));

        Assert.Equal(new IndexUpToDate(), await BuildAsync());

        Assert.Empty(_index.Calls);
        Assert.Empty(_embedder.DocumentBatches);
        Assert.Equal(new IndexStatus(IndexState.Ready, Searchable: true, 0, 0, Problem: null), _progress.Current);
    }

    [Fact]
    public async Task Without_an_index_every_ready_document_of_every_tenant_is_indexed_from_its_stored_text()
    {
        var mine = TestDocuments.Ready("sop.pdf");
        var theirs = TestDocuments.UploadedBy(TestUser.New(), "milik-tenant-lain.pdf");
        theirs.MarkReady(9, theirs.UploadedAt);
        var processing = TestDocuments.Upload("masih-diproses.pdf");
        var failed = TestDocuments.Upload("gagal.pdf");
        failed.MarkFailed("rusak", failed.UploadedAt);
        foreach (var document in new[] { mine, theirs, processing, failed })
        {
            _repository.Seed(document);
        }

        Assert.Equal(new IndexBuilt(Documents: 2, Chunks: 2, Replaced: null), await BuildAsync());

        Assert.Equal(new[] { mine.Id, theirs.Id }.Order(), _index.Chunks.Select(chunk => chunk.DocumentId).Order());
        Assert.All(_index.Chunks, chunk => Assert.Equal("Prosedur ganti mold.", chunk.Text));
        Assert.Equal(Wanted, _index.Recipe);
        Assert.Equal(1, _repository.ChunkCounts[theirs.Id]);
        Assert.Equal(new IndexStatus(IndexState.Ready, Searchable: true, 2, 2, Problem: null), _progress.Current);
    }

    public static TheoryData<string> OtherSettings => ["model", "question prefix", "passages", "schema"];

    [Theory]
    [MemberData(nameof(OtherSettings))]
    public async Task An_index_built_with_other_settings_is_replaced_only_when_the_new_one_is_complete(string changed)
    {
        var old = changed switch
        {
            "model" => Wanted with { Embedding = Wanted.Embedding with { Model = "other" } },
            "question prefix" => Wanted with { Embedding = Wanted.Embedding with { QueryPrefix = "query: " } },
            "passages" => Wanted with { Passages = "other" },
            _ => Wanted with { Schema = Wanted.Schema - 1 },
        };
        _index.Recipe = old;
        var document = TestDocuments.Ready("sop.pdf");
        _repository.Seed(document);
        _index.Seed(new KnowledgeChunk(document.Id, 0, 1, "potongan lama", OldVector));
        (IndexRecipe?, string, IndexStatus)? during = null;
        _embedder.OnBatch = _ => during = (_index.Recipe, _index.Chunks[0].Text, _progress.Current);

        var outcome = await BuildAsync();

        Assert.Equal((old, "potongan lama", new IndexStatus(IndexState.Building, Searchable: true, 0, 1, Problem: null)), during);
        Assert.Equal(new IndexBuilt(Documents: 1, Chunks: 1, Replaced: old), outcome);
        Assert.Equal("Prosedur ganti mold.", Assert.Single(_index.Chunks).Text);
        Assert.Equal(["begin build", "build 1", "finish build"], _index.Calls);
    }

    [Fact]
    public async Task When_the_embedding_model_fails_the_index_in_use_stays_and_the_reason_is_shown()
    {
        var old = Wanted with { Passages = "other" };
        _index.Recipe = old;
        _repository.Seed(TestDocuments.Ready("sop.pdf"));
        _embedder.FailOnBatch = (1, new EmbeddingModelException(EmbeddingModelError.Unavailable, "Ollama is not reachable."));

        await Assert.ThrowsAsync<EmbeddingModelException>(BuildAsync);

        Assert.Equal(old, _index.Recipe);
        Assert.DoesNotContain("finish build", _index.Calls);
        Assert.Equal((IndexState.Waiting, true, "Ollama is not reachable."), (_progress.Current.State, _progress.Current.Searchable, _progress.Current.Problem));
    }

    [Fact]
    public async Task A_bug_is_shown_without_its_internal_details()
    {
        _repository.Seed(TestDocuments.Ready("sop.pdf"));
        _embedder.FailOnBatch = (1, new InvalidOperationException("Sequence contains no elements at Foo.Bar()"));

        await Assert.ThrowsAsync<InvalidOperationException>(BuildAsync);

        Assert.Equal((IndexState.Waiting, false), (_progress.Current.State, _progress.Current.Searchable));
        Assert.DoesNotContain("Foo.Bar", _progress.Current.Problem, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Without_documents_an_empty_index_is_made_so_uploads_have_a_place()
    {
        Assert.Equal(new IndexBuilt(Documents: 0, Chunks: 0, Replaced: null), await BuildAsync());

        Assert.Equal(Wanted, _index.Recipe);
    }

    private Task<BuildIndexOutcome> BuildAsync() =>
        new BuildIndexHandler(
                _repository, _index, new DocumentIndexer(new FakeTextChunker(), _embedder, new ChatActivity(), new KnowledgeOptions()), _progress)
            .Handle(new BuildIndexCommand(), Ct).AsTask();
}
