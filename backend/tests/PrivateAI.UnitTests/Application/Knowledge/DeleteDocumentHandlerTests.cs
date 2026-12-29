using PrivateAI.Knowledge.Application;
using PrivateAI.Knowledge.Application.CleanUpDocument;
using PrivateAI.Knowledge.Application.DeleteDocument;
using PrivateAI.Knowledge.Contracts;
using PrivateAI.Knowledge.Domain;

namespace PrivateAI.UnitTests.Application.Knowledge;

/// <summary>
/// Deleting is two use cases: the user's marks the document, the background worker's cleans it up. The second one also cleans up a
/// document that a newer version replaced.
/// </summary>
public sealed class DeleteDocumentHandlerTests
{
    private readonly InMemoryKnowledgeDocumentRepository _repository = new();
    private readonly InMemoryKnowledgeIndex _index = new();
    private readonly RecordingProcessingScheduler _scheduler = new();

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Deleting_hides_the_document_and_leaves_the_removing_to_the_background_worker()
    {
        var document = Seed();

        Assert.True(await DeleteAsync(document.Id));

        Assert.Empty(_repository.Documents);
        Assert.Equal([new UnfinishedDocument(document.Id, document.OwnerId, document.TenantId, DocumentStatus.Deleting)], _scheduler.Scheduled);
        Assert.Empty(_index.Calls); // so it also works while the index is down
    }

    [Fact]
    public async Task Unknown_document_is_reported_as_not_found()
    {
        // It may be a document of another organisation, whose entries are in the same index.
        Assert.False(await DeleteAsync(Guid.CreateVersion7()));
        Assert.Empty(_scheduler.Scheduled);
    }

    [Fact]
    public async Task Cleaning_up_removes_the_chunks_and_then_the_document()
    {
        var document = Seed();
        await DeleteAsync(document.Id);

        Assert.True(await CleanUpAsync(document.Id));

        Assert.Empty(_repository.Deleting);
        Assert.Empty(_index.Chunks);
        Assert.False(await CleanUpAsync(document.Id)); // nothing left to do
    }

    [Fact]
    public async Task Document_stays_marked_when_its_chunks_cannot_be_removed()
    {
        // Removing the row anyway would leave chunks in the index that nothing points to.
        var document = Seed();
        await DeleteAsync(document.Id);
        _index.Failure = new KnowledgeIndexException("Qdrant is not reachable.");

        await Assert.ThrowsAsync<KnowledgeIndexException>(() => CleanUpAsync(document.Id));

        Assert.Single(_repository.Deleting);
    }

    [Fact]
    public async Task Of_a_replaced_document_only_the_chunks_are_removed()
    {
        var document = Seed();
        document.MarkReplaced();

        Assert.True(await CleanUpAsync(document.Id));

        Assert.Empty(_index.Chunks);
        Assert.Single(_repository.Documents);
        Assert.Equal(0, _repository.ChunkCounts[document.Id]); // so the next start does not clean it up again
    }

    [Fact]
    public async Task A_document_in_force_is_not_cleaned_up()
    {
        var document = Seed();

        Assert.False(await CleanUpAsync(document.Id));

        Assert.Single(_index.Chunks);
        Assert.Single(_repository.Documents);
    }

    private KnowledgeDocument Seed()
    {
        var document = TestDocuments.Ready("sop-mold.pdf");
        _repository.Seed(document);
        _index.Seed(TestChunks.Of(document, 0, 1, "Prosedur ganti mold."));
        return document;
    }

    private async Task<bool> DeleteAsync(Guid id) =>
        await new DeleteDocumentHandler(_repository, _scheduler).Handle(new DeleteDocumentCommand(id), Ct);

    private async Task<bool> CleanUpAsync(Guid id) =>
        await new CleanUpDocumentHandler(_repository, _index).Handle(new CleanUpDocumentCommand(id), Ct);
}
