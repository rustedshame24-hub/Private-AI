using PrivateAI.Knowledge.Application;
using PrivateAI.Knowledge.Application.DeleteDocument;
using PrivateAI.Knowledge.Contracts;

namespace PrivateAI.UnitTests.Application.Knowledge;

public sealed class DeleteDocumentHandlerTests
{
    private static readonly float[] SomeVector = [1f];

    private readonly InMemoryKnowledgeDocumentRepository _repository = new();
    private readonly InMemoryKnowledgeIndex _index = new();

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Deleting_removes_the_chunks_first_and_then_the_document()
    {
        var document = TestDocuments.Ready("sop-mold.pdf");
        _repository.Seed(document);
        _index.Seed(new KnowledgeChunk(document.Id, 0, 1, "Prosedur ganti mold.", SomeVector));

        var deleted = await DeleteAsync(document.Id);

        Assert.True(deleted);
        Assert.Empty(_repository.Documents);
        Assert.Empty(_index.Chunks);
        Assert.Equal([$"delete {document.Id}"], _index.Calls);
    }

    [Fact]
    public async Task Unknown_document_is_reported_as_not_found_and_the_index_is_left_alone()
    {
        // It may be a document of another organisation, whose entries are in the same index.
        Assert.False(await DeleteAsync(Guid.CreateVersion7()));
        Assert.Empty(_index.Calls);
    }

    [Fact]
    public async Task Document_is_kept_when_its_chunks_cannot_be_removed()
    {
        // Deleting the row anyway would leave chunks in the index that nothing points to.
        var document = TestDocuments.Ready("sop-mold.pdf");
        _repository.Seed(document);
        _index.Failure = new KnowledgeIndexException("Qdrant is not reachable.");

        await Assert.ThrowsAsync<KnowledgeIndexException>(() => DeleteAsync(document.Id));

        Assert.Single(_repository.Documents);
    }

    private async Task<bool> DeleteAsync(Guid id) =>
        await new DeleteDocumentHandler(_repository, _index).Handle(new DeleteDocumentCommand(id), Ct);
}
