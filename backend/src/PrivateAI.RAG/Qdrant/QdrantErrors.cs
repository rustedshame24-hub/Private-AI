using Grpc.Core;

namespace PrivateAI.RAG.Qdrant;

/// <summary>Explains Qdrant's gRPC errors in words the user can act on (what is wrong, what to run).</summary>
internal static class QdrantErrors
{
    public static string Explain(RpcException exception, QdrantOptions options, string action) => exception.StatusCode switch
    {
        StatusCode.Unavailable or StatusCode.DeadlineExceeded =>
            $"Qdrant is not reachable at {options.Url} or did not answer within {options.RequestTimeout}. Is the container running?",
        StatusCode.Unauthenticated or StatusCode.PermissionDenied =>
            "Qdrant rejected the API key. Run scripts/set-api-secrets.ps1 again so the API uses QDRANT_API_KEY from infrastructure/.env.",
        _ => $"Qdrant could not {action}: {exception.Status.Detail}",
    };
}
