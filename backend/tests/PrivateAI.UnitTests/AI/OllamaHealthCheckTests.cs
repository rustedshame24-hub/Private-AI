using System.Net;
using Microsoft.Extensions.Diagnostics.HealthChecks;
using PrivateAI.AI.Ollama;

namespace PrivateAI.UnitTests.AI;

public sealed class OllamaHealthCheckTests
{
    private static readonly Uri OllamaUrl = new("http://127.0.0.1:11434/");

    [Fact]
    public async Task Healthy_when_ollama_answers_the_version_endpoint()
    {
        var handler = FakeHttpMessageHandler.Returning(HttpStatusCode.OK, """{"version":"0.40.22"}""");

        var result = await CheckAsync(handler);

        Assert.Equal(HealthStatus.Healthy, result.Status);
        Assert.Equal(new Uri(OllamaUrl, "api/version"), Assert.Single(handler.Requests).Uri);
    }

    [Fact]
    public async Task Unhealthy_when_ollama_is_not_reachable()
    {
        var handler = FakeHttpMessageHandler.Throwing(new HttpRequestException("No connection could be made."));

        var result = await CheckAsync(handler);

        Assert.Equal(HealthStatus.Unhealthy, result.Status);
    }

    [Fact]
    public async Task Unhealthy_when_ollama_returns_an_error_status()
    {
        var handler = FakeHttpMessageHandler.Returning(HttpStatusCode.InternalServerError, "{}");

        var result = await CheckAsync(handler);

        Assert.Equal(HealthStatus.Unhealthy, result.Status);
    }

    private static Task<HealthCheckResult> CheckAsync(HttpMessageHandler handler) =>
        new OllamaHealthCheck(new SingleClientFactory(handler))
            .CheckHealthAsync(new HealthCheckContext(), TestContext.Current.CancellationToken);

    private sealed class SingleClientFactory(HttpMessageHandler handler) : IHttpClientFactory
    {
        public HttpClient CreateClient(string name) =>
            new(handler, disposeHandler: false) { BaseAddress = OllamaUrl };
    }
}
