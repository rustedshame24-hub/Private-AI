using System.Diagnostics;
using Mediator;
using PrivateAI.API.Identity;
using PrivateAI.Knowledge.Application;
using PrivateAI.Knowledge.Application.BuildIndex;
using PrivateAI.Knowledge.Application.CleanUpDocument;
using PrivateAI.Knowledge.Application.ListUnfinishedDocuments;
using PrivateAI.Knowledge.Application.ProcessDocument;
using PrivateAI.Knowledge.Contracts;
using PrivateAI.Knowledge.Domain;
using PrivateAI.SharedKernel.Diagnostics;

namespace PrivateAI.API.Knowledge;

/// <summary>
/// Makes uploaded documents searchable and cleans up deleted and replaced ones in the background, one at a time (the embedding model
/// runs on the CPU; several at once would only compete for it). On start it first makes sure the index was built with today's
/// settings, building it again when not, and then queues documents an earlier run left unfinished. Each document is handled as
/// the user who uploaded it, and logged with an id of its own. A failing document is logged and never stops the worker or the API.
/// </summary>
internal sealed partial class DocumentProcessingWorker(
    DocumentProcessingChannel channel,
    IServiceScopeFactory scopeFactory,
    TimeProvider timeProvider,
    ILogger<DocumentProcessingWorker> logger) : BackgroundService
{
    private static readonly TimeSpan FirstRetry = TimeSpan.FromSeconds(1);
    private static readonly TimeSpan LongestRetry = TimeSpan.FromMinutes(1);

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        await BuildIndexAsync(stoppingToken);
        await ResumeUnfinishedAsync(stoppingToken);
        await foreach (var document in channel.ReadAllAsync(stoppingToken))
        {
            await FinishAsync(document, stoppingToken);
        }
    }

    /// <summary>
    /// Keeps trying until the index is in order: Ollama and Qdrant are often still starting when the API is. Uploads wait
    /// meanwhile, as there is no index with today's settings to put them in.
    /// </summary>
    private async Task BuildIndexAsync(CancellationToken stoppingToken)
    {
        for (var wait = FirstRetry; !await TryBuildIndexAsync(stoppingToken); wait = wait * 2 < LongestRetry ? wait * 2 : LongestRetry)
        {
            await Task.Delay(wait, timeProvider, stoppingToken);
        }
    }

    private async Task<bool> TryBuildIndexAsync(CancellationToken stoppingToken)
    {
        using var trace = CurrentTrace.Begin("build index");
        var timer = Stopwatch.StartNew();
        try
        {
            await using var scope = scopeFactory.CreateAsyncScope();
            var outcome = await scope.ServiceProvider.GetRequiredService<ISender>().Send(new BuildIndexCommand(), stoppingToken);
            if (outcome is IndexBuilt built)
            {
                LogIndexBuilt(logger, built.Documents, built.Chunks, timer.ElapsedMilliseconds, built.Replaced);
            }

            return true;
        }
        catch (Exception exception) when (exception is EmbeddingModelException or KnowledgeIndexException)
        {
            LogIndexWaits(logger, exception.Message);
            return false;
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            LogIndexCrashed(logger, exception);
            return false;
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

    private Task FinishAsync(UnfinishedDocument document, CancellationToken stoppingToken) =>
        document.Status == DocumentStatus.Processing
            ? RunAsync(document, "process document", ProcessAsync, stoppingToken)
            : RunAsync(document, "clean up document", CleanUpAsync, stoppingToken);

    /// <summary>Runs the work on one document with an id of its own, as the user who uploaded it. A failure stays with that document.</summary>
    private async Task RunAsync(
        UnfinishedDocument document, string work, Func<ISender, Guid, CancellationToken, Task> action, CancellationToken stoppingToken)
    {
        using var trace = CurrentTrace.Begin(work);
        try
        {
            await using var scope = scopeFactory.CreateAsyncScope();
            scope.ServiceProvider.GetRequiredService<RequestUser>().ActAs(document.OwnerId, document.TenantId);
            await action(scope.ServiceProvider.GetRequiredService<ISender>(), document.Id, stoppingToken);
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
        {
            // The API is stopping: the document keeps its status and is resumed at the next start.
            throw;
        }
        catch (Exception exception)
        {
            // E.g. the database went down mid-way, or Qdrant while deleting. The next start tries it again.
            LogCrashed(logger, exception, document.Id, document.Status);
        }
    }

    private async Task ProcessAsync(ISender sender, Guid documentId, CancellationToken stoppingToken)
    {
        var timer = Stopwatch.StartNew();
        var outcome = await sender.Send(new ProcessDocumentCommand(documentId), stoppingToken);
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

    private async Task CleanUpAsync(ISender sender, Guid documentId, CancellationToken stoppingToken)
    {
        if (await sender.Send(new CleanUpDocumentCommand(documentId), stoppingToken))
        {
            LogCleanedUp(logger, documentId);
        }
    }

    [LoggerMessage(Level = LogLevel.Information, Message = "The document index was built: {Documents} documents, {Chunks} chunks in {ElapsedMs} ms. It replaces: {Replaced}")]
    private static partial void LogIndexBuilt(ILogger logger, int documents, int chunks, long elapsedMs, IndexRecipe? replaced);

    [LoggerMessage(Level = LogLevel.Warning, Message = "The document index is not ready and is tried again: {Reason}")]
    private static partial void LogIndexWaits(ILogger logger, string reason);

    [LoggerMessage(Level = LogLevel.Error, Message = "Building the document index crashed; it is tried again")]
    private static partial void LogIndexCrashed(ILogger logger, Exception exception);

    [LoggerMessage(Level = LogLevel.Information, Message = "Resuming {Count} documents left unfinished by an earlier run")]
    private static partial void LogResuming(ILogger logger, int count);

    [LoggerMessage(Level = LogLevel.Error, Message = "Could not look up documents left unfinished; they are retried at the next start")]
    private static partial void LogResumeFailed(ILogger logger, Exception exception);

    [LoggerMessage(Level = LogLevel.Information, Message = "Document {DocumentId} is ready: {ChunkCount} chunks in {ElapsedMs} ms")]
    private static partial void LogIndexed(ILogger logger, Guid documentId, int chunkCount, long elapsedMs);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Document {DocumentId} failed: {Reason}")]
    private static partial void LogFailed(ILogger logger, Exception? exception, Guid documentId, string reason);

    [LoggerMessage(Level = LogLevel.Information, Message = "Document {DocumentId} skipped: {Reason}")]
    private static partial void LogSkipped(ILogger logger, Guid documentId, string reason);

    [LoggerMessage(Level = LogLevel.Information, Message = "Document {DocumentId} was deleted or replaced, and is cleaned up")]
    private static partial void LogCleanedUp(ILogger logger, Guid documentId);

    [LoggerMessage(Level = LogLevel.Error, Message = "Work on document {DocumentId} crashed; it stays {Status} and is retried at the next start")]
    private static partial void LogCrashed(ILogger logger, Exception exception, Guid documentId, DocumentStatus status);
}
