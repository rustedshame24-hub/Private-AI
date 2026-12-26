using Mediator;
using PrivateAI.Knowledge.Contracts;
using PrivateAI.Knowledge.Domain;
using PrivateAI.SharedKernel.Chat;

namespace PrivateAI.Knowledge.Application.ProcessDocument;

/// <summary>
/// Use case "make an uploaded document searchable", run in the background: split the stored text into
/// chunks, embed them in batches, put them in the vector index, then mark the document ready or failed.
/// Before each batch it waits while a chat reply is being written (see <see cref="ChatActivity"/>).
/// </summary>
/// <remarks>
/// Safe to run again for the same document: chunks of an earlier, interrupted attempt are removed first.
/// Cancellation (the API shutting down) leaves the document in processing so it can resume later.
/// </remarks>
public sealed class ProcessDocumentHandler(
    IKnowledgeDocumentRepository repository,
    IKnowledgeUnitOfWork unitOfWork,
    ITextChunker chunker,
    ITextEmbedder embedder,
    IKnowledgeIndex index,
    ChatActivity chatActivity,
    KnowledgeOptions options,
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
            var chunks = chunker.Split(document.Kind, document.Sections);
            if (chunks.Count == 0)
            {
                return new DocumentProcessingFailed(document.Id, NoChunksReason, Cause: null);
            }

            await index.DeleteDocumentAsync(document.Id, cancellationToken);
            foreach (var batch in chunks.Chunk(options.EmbeddingBatchSize))
            {
                // The chat comes first: embedding on the CPU makes a reply many times slower.
                await chatActivity.WaitUntilIdleAsync(options.MaxChatPause, cancellationToken);
                var vectors = await EmbedAsync(batch, cancellationToken);
                await index.UpsertAsync(
                    [.. batch.Zip(vectors, (chunk, vector) =>
                        new KnowledgeChunk(document.Id, chunk.Index, chunk.PageNumber, chunk.Text, vector))],
                    cancellationToken);
            }

            return new DocumentIndexed(document.Id, chunks.Count);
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

    private async Task<IReadOnlyList<ReadOnlyMemory<float>>> EmbedAsync(TextChunk[] batch, CancellationToken cancellationToken)
    {
        var vectors = await embedder.EmbedDocumentsAsync([.. batch.Select(chunk => chunk.Text)], cancellationToken);
        if (vectors.Count != batch.Length)
        {
            // Zip would silently drop the chunks without a vector; fail loudly instead.
            throw new EmbeddingModelException(
                EmbeddingModelError.Failed,
                $"The embedding model returned {vectors.Count} vectors for {batch.Length} chunks.");
        }

        return vectors;
    }
}
