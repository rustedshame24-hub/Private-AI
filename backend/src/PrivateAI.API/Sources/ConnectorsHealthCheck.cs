using Microsoft.Extensions.Diagnostics.HealthChecks;
using PrivateAI.Sources.Connectors;

namespace PrivateAI.API.Sources;

/// <summary>
/// Degraded, not unhealthy, while a connector is not connected: the chat still works, and that system's questions are
/// answered with "cannot be reached". Reads the state only; reaching a system is left to the questions and the start.
/// </summary>
internal sealed class ConnectorsHealthCheck(ConnectorRegistry registry) : IHealthCheck
{
    public Task<HealthCheckResult> CheckHealthAsync(HealthCheckContext context, CancellationToken cancellationToken = default)
    {
        var notConnected = registry.Statuses.Where(connector => !connector.Connected).Select(connector => connector.Id).ToList();
        return Task.FromResult(notConnected.Count == 0
            ? HealthCheckResult.Healthy()
            : HealthCheckResult.Degraded($"Not connected: {string.Join(", ", notConnected)}."));
    }
}
