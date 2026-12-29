using Mediator;
using PrivateAI.Knowledge.Contracts;

namespace PrivateAI.Knowledge.Application.BuildIndex;

/// <summary>
/// Use case "the settings of the index changed": build a new index from the stored text of every ready document, and put it
/// in use when it is complete. Until then the old index answers, so a build that fails or is interrupted changes nothing.
/// </summary>
public sealed class BuildIndexHandler(
    IKnowledgeDocumentRepository documents,
    IKnowledgeIndex index,
    DocumentIndexer indexer,
    IndexProgress progress) : ICommandHandler<BuildIndexCommand, BuildIndexOutcome>
{
    private const string UnexpectedErrorReason = "An unexpected error stopped the building of the index. The API log has the details.";

    /// <exception cref="EmbeddingModelException">The embedding model is unavailable; the index in use stays.</exception>
    /// <exception cref="KnowledgeIndexException">The index server is unavailable; the index in use stays.</exception>
    public async ValueTask<BuildIndexOutcome> Handle(BuildIndexCommand command, CancellationToken cancellationToken)
    {
        try
        {
            return await BuildAsync(cancellationToken);
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            // Expected outages have messages written for the user; anything else may hold internals.
            progress.Wait(exception is EmbeddingModelException or KnowledgeIndexException ? exception.Message : UnexpectedErrorReason);
            throw;
        }
    }

    private async Task<BuildIndexOutcome> BuildAsync(CancellationToken cancellationToken)
    {
        var used = await index.FindRecipeAsync(cancellationToken);
        if (used == indexer.Recipe)
        {
            progress.Finish();
            return new IndexUpToDate();
        }

        var ready = await documents.ListReadyOfEveryTenantAsync(cancellationToken);
        progress.Begin(ready.Count, searchable: used is not null);
        var build = await index.BeginBuildAsync(indexer.Recipe, cancellationToken);
        var chunkCount = 0;
        foreach (var id in ready)
        {
            if (await documents.ReadOfAnyTenantAsync(id, cancellationToken) is { } document)
            {
                var added = await indexer.IndexAsync(document, build.UpsertAsync, cancellationToken);
                await documents.SetChunkCountAsync(id, added, cancellationToken);
                chunkCount += added;
            }

            progress.DocumentDone();
        }

        await build.FinishAsync(cancellationToken);
        progress.Finish();
        return new IndexBuilt(ready.Count, chunkCount, used);
    }
}
