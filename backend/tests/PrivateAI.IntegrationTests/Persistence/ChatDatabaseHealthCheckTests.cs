using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Diagnostics.HealthChecks;
using PrivateAI.TestSupport;

namespace PrivateAI.IntegrationTests.Persistence;

[Collection(PostgresCollectionDefinition.Name)]
public sealed class ChatDatabaseHealthCheckTests(PostgresFixture postgres)
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Healthy_when_the_database_is_reachable()
    {
        postgres.SkipIfUnavailable();

        var report = await postgres.Services.GetRequiredService<HealthCheckService>().CheckHealthAsync(Ct);

        Assert.Equal(HealthStatus.Healthy, report.Entries["postgres"].Status);
    }

    [Fact]
    public async Task Unhealthy_when_the_database_is_not_reachable()
    {
        // Port 1 on this machine: nothing listens there, so the connection is refused.
        await using var services = PostgresFixture.BuildServices(
            "Host=127.0.0.1;Port=1;Database=none;Username=none;Password=none;Timeout=3");

        var report = await services.GetRequiredService<HealthCheckService>().CheckHealthAsync(Ct);

        Assert.Equal(HealthStatus.Unhealthy, report.Entries["postgres"].Status);
    }
}
