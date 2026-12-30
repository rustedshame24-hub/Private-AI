using PrivateAI.Knowledge.Application;
using PrivateAI.Knowledge.Application.ProcessDocument;
using PrivateAI.Knowledge.Contracts;
using PrivateAI.Knowledge.Domain;
using PrivateAI.SharedKernel.Chat;

namespace PrivateAI.UnitTests.Application.Knowledge;

public sealed class ProcessDocumentHandlerTests
{
    private static readonly DateTimeOffset T0 = new(2026, 12, 17, 9, 0, 0, TimeSpan.Zero);
    private static readonly DateTimeOffset Done = T0.AddSeconds(30);

    private readonly InMemoryKnowledgeDocumentRepository _repository = new();
    private readonly FakeTextChunker _chunker = new();
    private readonly FakeTextEmbedder _embedder = new();
    private readonly InMemoryKnowledgeIndex _index = new();
    private readonly RecordingProcessingScheduler _scheduler = new();
    private readonly FixedTimeProvider _clock = new(Done);
    private readonly KnowledgeOptions _options = new() { EmbeddingBatchSize = 2 };
    private readonly ChatActivity _chatActivity = new();

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    // --- Success ---

    [Fact]
    public async Task Chunks_are_embedded_in_batches_indexed_and_the_document_becomes_ready()
    {
        var document = Seed(FiveSections());

        var outcome = await ProcessAsync(document.Id);

        Assert.Equal(new DocumentIndexed(document.Id, 5), outcome);
        Assert.Equal([2, 2, 1], _embedder.DocumentBatches.Select(batch => batch.Count));
        Assert.Equal(DocumentStatus.Ready, document.Status);
        Assert.Equal(5, document.ChunkCount);
        Assert.Equal(Done, document.ProcessedAt);
        Assert.Equal(1, _repository.SaveCount);
    }

    [Fact]
    public async Task Each_indexed_chunk_keeps_its_document_position_page_text_and_vector()
    {
        var document = Seed(FiveSections());

        await ProcessAsync(document.Id);

        Assert.Equal(5, _index.Chunks.Count);
        var third = _index.Chunks[2];
        Assert.Equal(document.Id, third.DocumentId);
        Assert.Equal((document.TenantId, document.OwnerId), (third.TenantId, third.OwnerId));
        Assert.Equal((2, 3, "Halaman tiga."), (third.Content.Index, third.Content.PageNumber, third.Content.Text));
        Assert.Equal(FakeTextEmbedder.VectorFor("dokumen\n\nHalaman tiga.", batchNumber: 2).ToArray(), third.Vector.ToArray());
    }

    /// <summary>"Ganti setiap 4.000 jam" is close to a question about machine M-05 only when the vector knows it is about M-05.</summary>
    [Fact]
    public async Task Vector_is_made_of_the_text_below_its_headings_or_below_the_name_of_the_file()
    {
        var document = Seed(FiveSections()[..2]);
        _chunker.Script =
        [
            new TextChunk(0, 1, "Mesin M-05 › Oli", "\n\n", "Ganti setiap 4.000 jam."),
            new TextChunk(1, 2, null, "\n\n", "Catat di buku log."),
        ];

        await ProcessAsync(document.Id);

        Assert.Equal(["Mesin M-05 › Oli\n\nGanti setiap 4.000 jam.", "dokumen\n\nCatat di buku log."], Assert.Single(_embedder.DocumentBatches));
        Assert.Equal(["Ganti setiap 4.000 jam.", "Catat di buku log."], _index.Chunks.Select(chunk => chunk.Content.Text));
    }

    [Fact]
    public async Task Each_chunk_is_indexed_with_the_codes_in_its_text_its_headings_and_the_name_of_the_file()
    {
        var document = Seed(FiveSections()[..2], fileName: "laporan-wo-2026-0134.pdf");
        _chunker.Script =
        [
            new TextChunk(0, 1, "Mesin M-05 › Oli", "\n\n", "Pakai HX-46."),
            new TextChunk(1, 2, null, "\n\n", "Catat di buku log."),
        ];

        await ProcessAsync(document.Id);

        Assert.Superset(new HashSet<string> { "wo-2026-134", "m-5", "hx-46" }, _index.Chunks[0].Codes.ToHashSet());
        Assert.Contains("wo-2026-134", _index.Chunks[1].Codes);
        Assert.DoesNotContain("m-5", _index.Chunks[1].Codes);
    }

    [Fact]
    public async Task Chunker_gets_the_document_kind_and_its_stored_text()
    {
        var document = Seed([new DocumentSection(null, "# Judul\n\nIsi.")], DocumentKind.Markdown);

        await ProcessAsync(document.Id);

        Assert.Equal(DocumentKind.Markdown, _chunker.LastKind);
        Assert.Equal(document.Sections, _chunker.LastSections);
    }

    [Fact]
    public async Task Chunks_left_by_an_earlier_attempt_are_removed_before_indexing()
    {
        var document = Seed(FiveSections());
        _index.Seed(TestChunks.Of(document, 7, 9, "sisa percobaan lama"));

        await ProcessAsync(document.Id);

        Assert.Equal($"delete {document.Id}", _index.Calls[0]);
        Assert.DoesNotContain(_index.Chunks, chunk => chunk.Content.Text == "sisa percobaan lama");
    }

    // --- Nothing to do ---

    [Fact]
    public async Task Missing_document_is_skipped()
    {
        var id = Guid.CreateVersion7();

        var outcome = await ProcessAsync(id);

        Assert.Equal(id, Assert.IsType<DocumentProcessingSkipped>(outcome).DocumentId);
        Assert.Empty(_index.Calls);
        Assert.Equal(0, _repository.SaveCount);
    }

    [Fact]
    public async Task Document_that_already_finished_is_not_processed_again()
    {
        var document = Seed(FiveSections());
        document.MarkReady(5, T0);

        var outcome = await ProcessAsync(document.Id);

        Assert.IsType<DocumentProcessingSkipped>(outcome);
        Assert.Empty(_embedder.DocumentBatches);
        Assert.Empty(_index.Calls);
    }

    // --- Failures ---

    [Fact]
    public async Task Embedding_model_failure_marks_the_document_failed_with_its_message()
    {
        var document = Seed(FiveSections());
        var failure = new EmbeddingModelException(
            EmbeddingModelError.ModelNotFound, "Embedding model 'nomic-embed-text:v1.5' is not installed.");
        _embedder.FailOnBatch = (2, failure);

        var outcome = await ProcessAsync(document.Id);

        var failed = Assert.IsType<DocumentProcessingFailed>(outcome);
        Assert.Same(failure, failed.Cause);
        Assert.Equal(DocumentStatus.Failed, document.Status);
        Assert.Equal(failure.Message, document.FailureReason);
        Assert.Equal(Done, document.ProcessedAt);
        Assert.Equal(1, _repository.SaveCount);
    }

    [Fact]
    public async Task Vector_index_failure_marks_the_document_failed_with_its_message()
    {
        var document = Seed(FiveSections());
        _index.Failure = new KnowledgeIndexException("Qdrant is not reachable at localhost:6334.");

        var outcome = await ProcessAsync(document.Id);

        Assert.IsType<DocumentProcessingFailed>(outcome);
        Assert.Equal(DocumentStatus.Failed, document.Status);
        Assert.Equal("Qdrant is not reachable at localhost:6334.", document.FailureReason);
    }

    [Fact]
    public async Task Missing_vectors_fail_the_document_instead_of_silently_skipping_chunks()
    {
        var document = Seed(FiveSections());
        _embedder.DropLastVector = true;

        var outcome = await ProcessAsync(document.Id);

        var failed = Assert.IsType<DocumentProcessingFailed>(outcome);
        Assert.Equal(EmbeddingModelError.Failed, Assert.IsType<EmbeddingModelException>(failed.Cause).Error);
        Assert.Equal(DocumentStatus.Failed, document.Status);
    }

    [Fact]
    public async Task Text_that_yields_no_chunks_marks_the_document_failed()
    {
        var document = Seed(FiveSections());
        _chunker.Script = [];

        var outcome = await ProcessAsync(document.Id);

        Assert.IsType<DocumentProcessingFailed>(outcome);
        Assert.Equal(DocumentStatus.Failed, document.Status);
        Assert.Empty(_embedder.DocumentBatches);
    }

    [Fact]
    public async Task Unexpected_error_marks_the_document_failed_without_exposing_internal_details()
    {
        var document = Seed(FiveSections());
        var bug = new InvalidOperationException("Sequence contains no elements at Foo.Bar()");
        _embedder.FailOnBatch = (1, bug);

        var outcome = await ProcessAsync(document.Id);

        Assert.Same(bug, Assert.IsType<DocumentProcessingFailed>(outcome).Cause);
        Assert.Equal(DocumentStatus.Failed, document.Status);
        Assert.DoesNotContain("Foo.Bar", document.FailureReason, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Cancellation_leaves_the_document_processing_so_it_can_resume_later()
    {
        var document = Seed(FiveSections());
        _embedder.FailOnBatch = (1, new OperationCanceledException());

        await Assert.ThrowsAsync<OperationCanceledException>(() => ProcessAsync(document.Id));

        Assert.Equal(DocumentStatus.Processing, document.Status);
        Assert.Equal(0, _repository.SaveCount);
    }

    [Fact]
    public async Task Document_deleted_during_processing_has_its_new_chunks_removed()
    {
        var document = Seed(FiveSections());
        _repository.DeletedConcurrently = document.Id;

        var outcome = await ProcessAsync(document.Id);

        Assert.IsType<DocumentProcessingSkipped>(outcome);
        Assert.Equal($"delete {document.Id}", _index.Calls[^1]);
        Assert.Empty(_index.Chunks);
    }

    // --- Versions ---

    [Fact]
    public async Task A_newer_version_that_is_ready_replaces_the_older_one_in_the_same_save()
    {
        var (older, newer) = SeedTwoVersions();

        await ProcessAsync(newer.Id);

        Assert.Equal((DocumentStatus.Replaced, DocumentStatus.Ready), (older.Status, newer.Status));
        Assert.Equal(1, _repository.SaveCount);
        // Its chunks are removed by the background worker, which also finishes that after a restart.
        Assert.Equal([new UnfinishedDocument(older.Id, older.OwnerId, older.TenantId, DocumentStatus.Replaced)], _scheduler.Scheduled);
    }

    [Fact]
    public async Task A_newer_version_that_fails_leaves_the_older_one_in_force()
    {
        var (older, newer) = SeedTwoVersions();
        _embedder.FailOnBatch = (1, new EmbeddingModelException(EmbeddingModelError.Unavailable, "Ollama is not reachable."));

        await ProcessAsync(newer.Id);

        Assert.Equal((DocumentStatus.Ready, DocumentStatus.Failed), (older.Status, newer.Status));
        Assert.Empty(_scheduler.Scheduled);
    }

    [Fact]
    public async Task A_newer_version_is_ready_even_when_the_older_one_is_deleted_at_the_same_moment()
    {
        var (older, newer) = SeedTwoVersions();
        _repository.DeletedConcurrently = older.Id;

        var outcome = await ProcessAsync(newer.Id);

        Assert.IsType<DocumentIndexed>(outcome);
        Assert.Equal(DocumentStatus.Ready, newer.Status);
        Assert.Equal(2, _repository.SaveCount);
        Assert.NotEmpty(_index.Chunks);
    }

    [Fact]
    public async Task A_newer_version_whose_older_one_is_gone_is_simply_ready()
    {
        var (older, newer) = SeedTwoVersions();
        await _repository.MarkDeletingAsync(older.Id, Ct);

        await ProcessAsync(newer.Id);

        Assert.Equal(DocumentStatus.Ready, newer.Status);
        Assert.Empty(_scheduler.Scheduled);
    }

    private (KnowledgeDocument Older, KnowledgeDocument Newer) SeedTwoVersions()
    {
        var older = TestDocuments.Ready("sop-mold.pdf", T0.AddDays(-1));
        var newer = TestDocuments.NewVersionOf(older);
        _repository.Seed(older);
        _repository.Seed(newer);
        return (older, newer);
    }

    // --- Chat comes first ---

    [Fact]
    public async Task Indexing_waits_while_a_chat_reply_is_being_written()
    {
        var document = Seed(FiveSections());
        var reply = _chatActivity.BeginReply();

        var processing = ProcessAsync(document.Id);
        await Task.Delay(TimeSpan.FromMilliseconds(100), Ct);
        Assert.Empty(_embedder.DocumentBatches);
        Assert.False(processing.IsCompleted);

        reply.Dispose();

        Assert.Equal(new DocumentIndexed(document.Id, 5), await processing);
    }

    [Fact]
    public async Task A_chat_that_starts_during_indexing_pauses_it_before_the_next_batch()
    {
        var document = Seed(FiveSections());
        IDisposable? reply = null;
        _embedder.OnBatch = batchNumber => reply ??= _chatActivity.BeginReply();

        var processing = ProcessAsync(document.Id);
        await Task.Delay(TimeSpan.FromMilliseconds(100), Ct);
        Assert.Single(_embedder.DocumentBatches);

        reply!.Dispose();

        Assert.Equal(new DocumentIndexed(document.Id, 5), await processing);
        Assert.Equal(3, _embedder.DocumentBatches.Count);
    }

    [Fact]
    public async Task Indexing_goes_on_after_the_longest_pause_when_the_chat_never_stops()
    {
        var document = Seed(FiveSections());
        _options.MaxChatPause = TimeSpan.FromMilliseconds(20);
        using var reply = _chatActivity.BeginReply();

        var outcome = await ProcessAsync(document.Id);

        Assert.Equal(new DocumentIndexed(document.Id, 5), outcome);
    }

    [Fact]
    public async Task Stopping_while_waiting_for_the_chat_leaves_the_document_processing()
    {
        var document = Seed(FiveSections());
        using var reply = _chatActivity.BeginReply();
        using var stopping = CancellationTokenSource.CreateLinkedTokenSource(Ct);

        var processing = CreateHandler().Handle(new ProcessDocumentCommand(document.Id), stopping.Token).AsTask();
        await stopping.CancelAsync();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => processing);
        Assert.Equal(DocumentStatus.Processing, document.Status);
        Assert.Empty(_embedder.DocumentBatches);
    }

    private static DocumentSection[] FiveSections() =>
    [
        new(1, "Halaman satu."),
        new(2, "Halaman dua."),
        new(3, "Halaman tiga."),
        new(4, "Halaman empat."),
        new(5, "Halaman lima."),
    ];

    private KnowledgeDocument Seed(DocumentSection[] sections, DocumentKind kind = DocumentKind.Pdf, string fileName = "dokumen.pdf")
    {
        var document = TestDocuments.Upload(fileName, T0, kind, sections);
        _repository.Seed(document);
        return document;
    }

    private Task<ProcessDocumentOutcome> ProcessAsync(Guid documentId) =>
        CreateHandler().Handle(new ProcessDocumentCommand(documentId), Ct).AsTask();

    private ProcessDocumentHandler CreateHandler() =>
        new(_repository, _repository, new DocumentIndexer(_chunker, _embedder, _chatActivity, _options), _index, _scheduler, _clock);
}
