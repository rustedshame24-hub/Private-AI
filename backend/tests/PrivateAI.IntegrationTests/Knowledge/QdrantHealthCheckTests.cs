using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Diagnostics.HealthChecks;
using PrivateAI.RAG;
using PrivateAI.TestSupport;

namespace PrivateAI.IntegrationTests.Knowledge;

/// <summary>GET /health includes Qdrant, so a stopped container or a wrong API key shows up there.</summary>
[Collection(QdrantCollectionDefinition.Name)]
public sealed class QdrantHealthCheckTests(QdrantFixture qdrant)
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Reachable_qdrant_with_the_right_key_is_healthy()
    {
        qdrant.SkipIfUnavailable();

        var report = await CheckAsync();

        Assert.Equal(HealthStatus.Healthy, report.Entries["qdrant"].Status);
    }

    [Fact]
    public async Task Wrong_api_key_is_unhealthy_and_says_how_to_fix_it()
    {
        qdrant.SkipIfUnavailable();

        var report = await CheckAsync(apiKey: "kunci-yang-salah");

        Assert.Equal(HealthStatus.Unhealthy, report.Status);
        Assert.Contains("set-api-secrets.ps1", report.Entries["qdrant"].Description, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Unreachable_qdrant_is_unhealthy()
    {
        qdrant.SkipIfUnavailable();

        var report = await CheckAsync(url: "http://127.0.0.1:1/");

        Assert.Equal(HealthStatus.Unhealthy, report.Status);
        Assert.Contains("not reachable", report.Entries["qdrant"].Description, StringComparison.Ordinal);
    }

    private async Task<HealthReport> CheckAsync(string? apiKey = null, string? url = null)
    {
        using var services = qdrant.BuildServices(
            "health_check", apiKey: apiKey, url: url, configure: services => services.AddHealthChecks().AddQdrant());
        return await services.GetRequiredService<HealthCheckService>().CheckHealthAsync(Ct);
    }
}
