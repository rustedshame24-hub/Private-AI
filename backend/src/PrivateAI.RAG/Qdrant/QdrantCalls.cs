using Grpc.Core;
using PrivateAI.Knowledge.Contracts;
using Qdrant.Client;

namespace PrivateAI.RAG.Qdrant;

/// <summary>Runs calls to Qdrant, turning its errors into <see cref="KnowledgeIndexException"/> with advice the user can act on.</summary>
internal sealed class QdrantCalls(QdrantOptions options)
{
    public static bool IsQdrantFailure(Exception exception) => exception is RpcException or QdrantException;

    /// <param name="call">One or more calls to Qdrant.</param>
    /// <param name="action">What they do, for the message: "Qdrant could not ...".</param>
    /// <param name="cancellationToken">The caller's token, to tell its cancellation from a failure.</param>
    public async Task<T> RunAsync<T>(Func<Task<T>> call, string action, CancellationToken cancellationToken)
    {
        try
        {
            return await call();
        }
        catch (RpcException exception) when (exception.StatusCode == StatusCode.Cancelled && cancellationToken.IsCancellationRequested)
        {
            // gRPC reports the caller's cancellation as an error; keep it a cancellation, or processing
            // would mark the document failed when the API is merely shutting down.
            throw new OperationCanceledException("The Qdrant call was cancelled.", exception, cancellationToken);
        }
        catch (RpcException exception)
        {
            throw new KnowledgeIndexException(QdrantErrors.Explain(exception, options, action), exception);
        }
        catch (QdrantException exception)
        {
            throw new KnowledgeIndexException($"Qdrant could not {action}: {exception.Message}", exception);
        }
    }
}
