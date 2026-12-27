using System.Diagnostics;
using Mediator;
using PrivateAI.API.Identity;
using PrivateAI.Knowledge.Application;
using PrivateAI.Knowledge.Application.ListUnfinishedDocuments;
using PrivateAI.Knowledge.Application.ProcessDocument;
using PrivateAI.SharedKernel.Diagnostics;

namespace PrivateAI.API.Knowledge;

/// <summary>
/// Makes uploaded documents searchable in the background, one at a time (the embedding model runs on the
/// CPU; several at once would only compete for it). On start it first queues documents an earlier run left
/// unfinished. Each document is processed as the user who uploaded it, and logged with an id of its own. A failing
/// document is logged and never stops the worker or the API.
/// </summary>
internal sealed partial class DocumentProcessingWorker(
    DocumentProcessingChannel channel,
    IServiceScopeFactory scopeFactory,
    ILogger<DocumentProcessingWorker> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        await ResumeUnfinishedAsync(stoppingToken);
        await foreach (var document in channel.ReadAllAsync(stoppingToken))
        {
            await ProcessAsync(document, stoppingToken);
        }
    }

    private async Task ResumeUnfinishedAsync(CancellationToken stoppingToken)
    {
        using var trace = CurrentTrace.Begin("resume documents");
        try
        {
            await using var scope = scopeFactory.CreateAsyncScope();
            var unfinished = await scope.ServiceProvider.GetRequiredService<ISender>().Send(new ListUnfinishedDocumentsQuery(), stoppingToken);
            foreach (var document in unfinished)
            {
                channel.Schedule(document);
            }

            if (unfinished.Count > 0)
            {
                LogResuming(logger, unfinished.Count);
            }
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            // Usually the database is down. New uploads still work once it is back; the unfinished ones
            // are picked up at the next start.
            LogResumeFailed(logger, exception);
        }
    }

    private async Task ProcessAsync(UnprocessedDocument document, CancellationToken stoppingToken)
    {
        using var trace = CurrentTrace.Begin("process document");
        var documentId = document.Id;
        var timer = Stopwatch.StartNew();
        try
        {
            await using var scope = scopeFactory.CreateAsyncScope();
            scope.ServiceProvider.GetRequiredService<RequestUser>().ActAs(document.OwnerId, document.TenantId);
            var outcome = await scope.ServiceProvider.GetRequiredService<ISender>().Send(new ProcessDocumentCommand(documentId), stoppingToken);
            var elapsedMs = timer.ElapsedMilliseconds;
            switch (outcome)
            {
                case DocumentIndexed indexed:
                    LogIndexed(logger, documentId, indexed.ChunkCount, elapsedMs);
                    break;
                case DocumentProcessingFailed failed:
                    LogFailed(logger, failed.Cause, documentId, failed.Reason);
                    break;
                case DocumentProcessingSkipped skipped:
                    LogSkipped(logger, documentId, skipped.Reason);
                    break;
                default:
                    throw new UnreachableException($"Unhandled outcome {outcome.GetType().Name}.");
            }
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
        {
            // The API is stopping: the document stays processing and is resumed at the next start.
            throw;
        }
        catch (Exception exception)
        {
            // E.g. the database went down mid-way. The document stays processing; the next start retries it.
            LogCrashed(logger, exception, documentId);
        }
    }

    [LoggerMessage(Level = LogLevel.Information, Message = "Resuming {Count} documents left processing by an earlier run")]
    private static partial void LogResuming(ILogger logger, int count);

    [LoggerMessage(Level = LogLevel.Error, Message = "Could not look up documents left processing; they are retried at the next start")]
    private static partial void LogResumeFailed(ILogger logger, Exception exception);

    [LoggerMessage(Level = LogLevel.Information, Message = "Document {DocumentId} is ready: {ChunkCount} chunks in {ElapsedMs} ms")]
    private static partial void LogIndexed(ILogger logger, Guid documentId, int chunkCount, long elapsedMs);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Document {DocumentId} failed: {Reason}")]
    private static partial void LogFailed(ILogger logger, Exception? exception, Guid documentId, string reason);

    [LoggerMessage(Level = LogLevel.Information, Message = "Document {DocumentId} skipped: {Reason}")]
    private static partial void LogSkipped(ILogger logger, Guid documentId, string reason);

    [LoggerMessage(Level = LogLevel.Error, Message = "Processing document {DocumentId} crashed; it stays processing and is retried at the next start")]
    private static partial void LogCrashed(ILogger logger, Exception exception, Guid documentId);
}
