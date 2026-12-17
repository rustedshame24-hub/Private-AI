using Grpc.Core;
using Microsoft.Extensions.Diagnostics.HealthChecks;
using Qdrant.Client;

namespace PrivateAI.RAG.Qdrant;

/// <summary>
/// Reports whether Qdrant answers and accepts the API key, so GET /health shows a stopped container or a
/// stale key. Lists collections rather than calling Qdrant's health endpoint, which needs no key.
/// </summary>
internal sealed class QdrantHealthCheck(QdrantClient client, QdrantOptions options) : IHealthCheck
{
    public async Task<HealthCheckResult> CheckHealthAsync(HealthCheckContext context, CancellationToken cancellationToken = default)
    {
        try
        {
            await client.ListCollectionsAsync(cancellationToken);
            return HealthCheckResult.Healthy("Qdrant is reachable and accepts the API key.");
        }
        catch (RpcException exception)
        {
            return HealthCheckResult.Unhealthy(QdrantErrors.Explain(exception, options, "list collections"), exception);
        }
    }
}
