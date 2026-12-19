using Microsoft.Extensions.Diagnostics.HealthChecks;

namespace PrivateAI.Infrastructure.Persistence;

/// <summary>Reports whether PostgreSQL accepts connections, so GET /health shows when the database is down.</summary>
internal sealed class ChatDatabaseHealthCheck(ChatDbContext db) : IHealthCheck
{
    public async Task<HealthCheckResult> CheckHealthAsync(
        HealthCheckContext context, CancellationToken cancellationToken = default) =>
        await db.Database.CanConnectAsync(cancellationToken)
            ? HealthCheckResult.Healthy("PostgreSQL is reachable.")
            : HealthCheckResult.Unhealthy("PostgreSQL is not reachable.");
}
