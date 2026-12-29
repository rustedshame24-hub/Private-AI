using Mediator;
using PrivateAI.Knowledge.Contracts;
using PrivateAI.Knowledge.Domain;

namespace PrivateAI.Knowledge.Application.ProcessDocument;

/// <summary>
/// Use case "make an uploaded document searchable", run in the background: put its chunks in the index in use
/// (<see cref="DocumentIndexer"/>), then mark the document ready or failed.
/// </summary>
/// <remarks>
/// Safe to run again for the same document: chunks of an earlier, interrupted attempt are removed first.
/// Cancellation (the API shutting down) leaves the document in processing so it can resume later.
/// </remarks>
public sealed class ProcessDocumentHandler(
    IKnowledgeDocumentRepository repository,
    IKnowledgeUnitOfWork unitOfWork,
    DocumentIndexer indexer,
    IKnowledgeIndex index,
    TimeProvider timeProvider) : ICommandHandler<ProcessDocumentCommand, ProcessDocumentOutcome>
{
    private const string NoChunksReason = "The document's text produced no chunks to index.";
    private const string UnexpectedErrorReason = "An unexpected error stopped processing. The API log has the details.";

    public async ValueTask<ProcessDocumentOutcome> Handle(ProcessDocumentCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);

        var documentId = command.DocumentId;
        var document = await repository.GetAsync(documentId, cancellationToken);
        if (document is null)
        {
            return new DocumentProcessingSkipped(documentId, "The document no longer exists.");
        }

        if (document.Status != DocumentStatus.Processing)
        {
            return new DocumentProcessingSkipped(documentId, $"The document is already {document.Status}.");
        }

        var outcome = await IndexAsync(document, cancellationToken);
        if (outcome is DocumentIndexed indexed)
        {
            document.MarkReady(indexed.ChunkCount, timeProvider.GetUtcNow());
        }
        else if (outcome is DocumentProcessingFailed failed)
        {
            document.MarkFailed(failed.Reason, timeProvider.GetUtcNow());
        }

        try
        {
            await unitOfWork.SaveChangesAsync(cancellationToken);
        }
        catch (KnowledgeDocumentDeletedException)
        {
            // Deleted while we were indexing: remove the chunks written meanwhile, or search would keep them.
            await index.DeleteDocumentAsync(documentId, cancellationToken);
            return new DocumentProcessingSkipped(documentId, "The document was deleted during processing.");
        }

        return outcome;
    }

    private async Task<ProcessDocumentOutcome> IndexAsync(KnowledgeDocument document, CancellationToken cancellationToken)
    {
        try
        {
            await index.DeleteDocumentAsync(document.Id, cancellationToken);
            var chunkCount = await indexer.IndexAsync(document, index.UpsertAsync, cancellationToken);
            return chunkCount == 0
                ? new DocumentProcessingFailed(document.Id, NoChunksReason, Cause: null)
                : new DocumentIndexed(document.Id, chunkCount);
        }
        catch (Exception exception) when (exception is EmbeddingModelException or KnowledgeIndexException)
        {
            // Expected outages; their messages are written for the user (what is down, what to run).
            return new DocumentProcessingFailed(document.Id, exception.Message, exception);
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            // A bug must not leave the document stuck in processing. The message may hold internals,
            // so the user gets a generic reason and the worker logs the exception.
            return new DocumentProcessingFailed(document.Id, UnexpectedErrorReason, exception);
        }
    }
}
