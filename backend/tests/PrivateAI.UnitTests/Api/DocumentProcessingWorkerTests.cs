using Microsoft.Extensions.DependencyInjection;
using PrivateAI.API.Knowledge;
using PrivateAI.API.Pipeline;
using PrivateAI.Knowledge.Application;
using PrivateAI.Knowledge.Contracts;
using PrivateAI.Knowledge.Domain;
using PrivateAI.SharedKernel.Chat;
using PrivateAI.SharedKernel.Diagnostics;
using PrivateAI.SharedKernel.Identity;
using PrivateAI.UnitTests.Application.Knowledge;
using PrivateAI.UnitTests.Identity;

namespace PrivateAI.UnitTests.Api;

/// <summary>
/// The background worker must keep going whatever one document does, and must leave interrupted work
/// for the next start. Runs the real worker and use case with in-memory fakes.
/// </summary>
public sealed class DocumentProcessingWorkerTests
{
    private static readonly TimeSpan WaitLimit = TimeSpan.FromSeconds(10);

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Documents_left_processing_by_an_earlier_run_are_processed_on_start()
    {
        var repository = new InMemoryKnowledgeDocumentRepository();
        var leftOver = TestDocuments.Upload("tertunda.pdf");
        repository.Seed(leftOver);
        using var services = BuildServices(repository);

        await RunWorkerAsync(services, async () => await WaitUntilAsync(() => leftOver.Status == DocumentStatus.Ready));

        Assert.Equal(DocumentStatus.Ready, leftOver.Status);
    }

    /// <summary>
    /// There is no request behind this work, yet it sees data and needs access like any other: each document is
    /// processed as the user who uploaded it, whether just uploaded or left by an earlier run.
    /// </summary>
    [Fact]
    public async Task Each_document_is_processed_as_the_user_who_uploaded_it()
    {
        var repository = new InMemoryKnowledgeDocumentRepository();
        var policy = new RecordingAccessPolicy(allows: true);
        var (first, second) = (TestUser.New(), TestUser.New());
        var leftOver = TestDocuments.UploadedBy(first, "tertunda.pdf");
        var uploaded = TestDocuments.UploadedBy(second, "baru.pdf");
        repository.Seed(leftOver);
        using var services = BuildServices(repository, policy: policy);

        await RunWorkerAsync(services, async () =>
        {
            await WaitUntilAsync(() => leftOver.Status == DocumentStatus.Ready);
            repository.Seed(uploaded);
            services.GetRequiredService<IDocumentProcessingScheduler>().Schedule(UnfinishedDocument.From(uploaded));
            await WaitUntilAsync(() => uploaded.Status == DocumentStatus.Ready);
        });

        Assert.Equal(
            [(first.UserId, first.TenantId), (second.UserId, second.TenantId)],
            policy.Asked.Where(asked => asked.UseCase == "ProcessDocumentCommand").Select(asked => (asked.User.UserId, asked.User.TenantId)));
    }

    [Fact]
    public async Task Each_document_is_processed_with_an_id_of_its_own()
    {
        var repository = new InMemoryKnowledgeDocumentRepository();
        var (first, second) = (TestDocuments.Upload("satu.pdf"), TestDocuments.Upload("dua.pdf"));
        repository.Seed(first);
        repository.Seed(second);
        var ids = new List<string?>();
        using var services = BuildServices(repository, new FakeTextEmbedder { OnBatch = _ => ids.Add(CurrentTrace.Id) });

        await RunWorkerAsync(services, async () =>
            await WaitUntilAsync(() => first.Status == DocumentStatus.Ready && second.Status == DocumentStatus.Ready));

        Assert.DoesNotContain(null, ids);
        Assert.Equal(2, ids.Distinct().Count());
    }

    [Fact]
    public async Task A_crash_on_one_document_does_not_stop_the_worker()
    {
        var repository = new InMemoryKnowledgeDocumentRepository();
        var crashing = TestDocuments.Upload("crash.pdf", at: new DateTimeOffset(2026, 12, 17, 8, 0, 0, TimeSpan.Zero));
        var next = TestDocuments.Upload("berikutnya.pdf", at: new DateTimeOffset(2026, 12, 17, 9, 0, 0, TimeSpan.Zero));
        repository.Seed(crashing);
        repository.Seed(next);
        repository.CrashOnGet.Add(crashing.Id);
        using var services = BuildServices(repository);

        await RunWorkerAsync(services, async () => await WaitUntilAsync(() => next.Status == DocumentStatus.Ready));

        // The crashed one is not marked failed: it stays processing and is retried at the next start.
        Assert.Equal(DocumentStatus.Processing, crashing.Status);
        Assert.Equal(DocumentStatus.Ready, next.Status);
    }

    [Fact]
    public async Task New_uploads_are_processed_even_when_unfinished_documents_cannot_be_looked_up()
    {
        var repository = new InMemoryKnowledgeDocumentRepository { ListFailure = new InvalidOperationException("Database is down.") };
        using var services = BuildServices(repository);
        var uploaded = TestDocuments.Upload("baru.pdf");

        await RunWorkerAsync(services, async () =>
        {
            repository.Seed(uploaded);
            services.GetRequiredService<IDocumentProcessingScheduler>().Schedule(UnfinishedDocument.From(uploaded));
            await WaitUntilAsync(() => uploaded.Status == DocumentStatus.Ready);
        });

        Assert.Equal(DocumentStatus.Ready, uploaded.Status);
    }

    [Fact]
    public async Task Stopping_in_the_middle_leaves_the_document_processing_for_the_next_start()
    {
        var repository = new InMemoryKnowledgeDocumentRepository();
        var document = TestDocuments.Upload("panjang.pdf");
        repository.Seed(document);
        var embedder = new EmbedderThatWaitsForever();
        using var services = BuildServices(repository, embedder);

        await RunWorkerAsync(services, async () => await embedder.Started.Task.WaitAsync(WaitLimit, Ct));

        Assert.Equal(DocumentStatus.Processing, document.Status);
    }

    [Fact]
    public async Task Documents_left_half_deleted_by_an_earlier_run_are_removed_on_start()
    {
        var repository = new InMemoryKnowledgeDocumentRepository();
        var document = TestDocuments.Ready("dihapus.pdf");
        repository.Seed(document);
        await repository.MarkDeletingAsync(document.Id, Ct);
        var index = new InMemoryKnowledgeIndex();
        index.Seed(TestChunks.Of(document, 0, 1, "Isi yang dihapus."));
        using var services = BuildServices(repository, index: index);

        await RunWorkerAsync(services, async () => await WaitUntilAsync(() => repository.Deleting.Count == 0));

        Assert.Empty(index.Chunks);
    }

    [Fact]
    public async Task Chunks_of_a_replaced_document_that_an_earlier_run_left_are_removed_on_start()
    {
        var repository = new InMemoryKnowledgeDocumentRepository();
        var document = TestDocuments.Ready("versi-lama.pdf");
        document.MarkReplaced();
        repository.Seed(document);
        var index = new InMemoryKnowledgeIndex();
        index.Seed(TestChunks.Of(document, 0, 1, "Aturan yang lama."));
        using var services = BuildServices(repository, index: index);

        await RunWorkerAsync(services, async () => await WaitUntilAsync(() => repository.ChunkCounts.ContainsKey(document.Id)));

        Assert.Empty(index.Chunks);
        Assert.Single(repository.Documents);
    }

    // --- The index ---

    [Fact]
    public async Task An_index_built_with_other_settings_is_built_again_before_uploads_are_processed()
    {
        var repository = new InMemoryKnowledgeDocumentRepository();
        var (ready, uploaded) = (TestDocuments.Ready("lama.pdf"), TestDocuments.Upload("baru.pdf"));
        repository.Seed(ready);
        repository.Seed(uploaded);
        var index = new InMemoryKnowledgeIndex { Recipe = InMemoryKnowledgeIndex.CurrentRecipe with { Passages = "other rules" } };
        using var services = BuildServices(repository, index: index);

        await RunWorkerAsync(services, async () => await WaitUntilAsync(() => uploaded.Status == DocumentStatus.Ready));

        Assert.Equal(InMemoryKnowledgeIndex.CurrentRecipe, index.Recipe);
        Assert.Equal([ready.Id, uploaded.Id], index.Chunks.Select(chunk => chunk.DocumentId));
        Assert.Equal(["begin build", "build 1", "finish build", $"delete {uploaded.Id}", "upsert 1"], index.Calls);
    }

    /// <summary>An upload while the index server is down used to fail; now it waits, as the server is often just starting too.</summary>
    [Fact]
    public async Task The_index_is_tried_again_until_it_answers_and_uploads_wait_for_it()
    {
        var repository = new InMemoryKnowledgeDocumentRepository();
        var uploaded = TestDocuments.Upload("baru.pdf");
        repository.Seed(uploaded);
        var index = new InMemoryKnowledgeIndex { Failure = new KnowledgeIndexException("Qdrant is not reachable.") };
        using var services = BuildServices(repository, index: index);
        var progress = services.GetRequiredService<IndexProgress>();

        await RunWorkerAsync(services, async () =>
        {
            await WaitUntilAsync(() => progress.Current.State == IndexState.Waiting);
            Assert.Equal("Qdrant is not reachable.", progress.Current.Problem);
            Assert.Equal(DocumentStatus.Processing, uploaded.Status);

            index.Failure = null;
            await WaitUntilAsync(() => uploaded.Status == DocumentStatus.Ready);
        });

        Assert.Equal(IndexState.Ready, progress.Current.State);
        Assert.Null(progress.Current.Problem);
    }

    /// <summary>The same registrations as the API, with in-memory adapters.</summary>
    private static ServiceProvider BuildServices(
        InMemoryKnowledgeDocumentRepository repository,
        ITextEmbedder? embedder = null,
        IAccessPolicy? policy = null,
        IKnowledgeIndex? index = null)
    {
        var services = new ServiceCollection()
            .AddLogging()
            .AddUseCasePipeline()
            .AddSingleton<IKnowledgeDocumentRepository>(repository)
            .AddSingleton<IKnowledgeUnitOfWork>(repository)
            .AddSingleton<IKnowledgeDocumentReadOnlyRepository>(repository)
            .AddSingleton<ITextChunker>(new FakeTextChunker())
            .AddSingleton(embedder ?? new FakeTextEmbedder())
            .AddSingleton(index ?? new InMemoryKnowledgeIndex())
            .AddSingleton<DocumentIndexer>()
            .AddSingleton<IndexProgress>()
            .AddSingleton(new KnowledgeOptions())
            .AddSingleton<ChatActivity>()
            .AddSingleton(TimeProvider.System)
            .AddSingleton<DocumentProcessingChannel>()
            .AddSingleton<IDocumentProcessingScheduler>(provider => provider.GetRequiredService<DocumentProcessingChannel>())
            .AddSingleton<DocumentProcessingWorker>()
            .AddSingleton(policy ?? new RecordingAccessPolicy(allows: true));
        return services.BuildServiceProvider(validateScopes: true);
    }

    /// <summary>Starts the worker, runs <paramref name="whileRunning"/>, then stops it like the API shutting down.</summary>
    private static async Task RunWorkerAsync(ServiceProvider services, Func<Task> whileRunning)
    {
        var worker = services.GetRequiredService<DocumentProcessingWorker>();
        await worker.StartAsync(Ct);
        try
        {
            await whileRunning();
        }
        finally
        {
            await worker.StopAsync(Ct);
        }
    }

    private static async Task WaitUntilAsync(Func<bool> condition)
    {
        var deadline = DateTimeOffset.UtcNow + WaitLimit;
        while (!condition())
        {
            Assert.True(DateTimeOffset.UtcNow < deadline, "The worker did not get there in time.");
            await Task.Delay(TimeSpan.FromMilliseconds(20), Ct);
        }
    }

    /// <summary>An embedding call that only ends when it is cancelled, like a long document when the API stops.</summary>
    private sealed class EmbedderThatWaitsForever : ITextEmbedder
    {
        public TaskCompletionSource Started { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public async Task<IReadOnlyList<ReadOnlyMemory<float>>> EmbedDocumentsAsync(IReadOnlyList<string> texts, CancellationToken cancellationToken)
        {
            Started.TrySetResult();
            await Task.Delay(Timeout.Infinite, cancellationToken);
            throw new InvalidOperationException("Unreachable: the delay only ends by cancellation.");
        }

        public EmbeddingRecipe Recipe { get; } = new FakeTextEmbedder().Recipe;

        public Task<ReadOnlyMemory<float>> EmbedQueryAsync(string text, EmbeddingRecipe recipe, CancellationToken cancellationToken) =>
            throw new NotSupportedException();
    }
}
