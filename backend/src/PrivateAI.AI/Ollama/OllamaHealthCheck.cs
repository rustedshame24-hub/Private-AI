using Microsoft.Extensions.Diagnostics.HealthChecks;

namespace PrivateAI.AI.Ollama;

/// <summary>Reports whether Ollama answers, so GET /health shows when the AI part is down.</summary>
internal sealed class OllamaHealthCheck(IHttpClientFactory httpClientFactory) : IHealthCheck
{
    private const string VersionPath = "api/version";

    public async Task<HealthCheckResult> CheckHealthAsync(
        HealthCheckContext context, CancellationToken cancellationToken = default)
    {
        using var client = httpClientFactory.CreateClient(AiServiceCollectionExtensions.OllamaHttpClientName);
        try
        {
            using var response = await client.GetAsync(VersionPath, cancellationToken);
            return response.IsSuccessStatusCode
                ? HealthCheckResult.Healthy("Ollama is reachable.")
                : HealthCheckResult.Unhealthy($"Ollama returned HTTP {(int)response.StatusCode}.");
        }
        catch (HttpRequestException exception)
        {
            return HealthCheckResult.Unhealthy($"Ollama is not reachable at {client.BaseAddress}.", exception);
        }
    }
}
