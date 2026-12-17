using System.Security.Cryptography;
using DotNet.Testcontainers.Builders;
using DotNet.Testcontainers.Containers;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using PrivateAI.RAG;

namespace PrivateAI.IntegrationTests.Knowledge;

/// <summary>
/// Starts a throwaway Qdrant in Docker (same image and API-key setup as docker-compose) and removes it
/// when the tests finish, so tests never touch the real knowledge base.
/// </summary>
public sealed class QdrantFixture : IAsyncLifetime
{
    private const string Image = "qdrant/qdrant:v1.20.4";
    private const int GrpcPort = 6334;
    private const int HttpPort = 6333;

    private IContainer? _container;
    private string? _skipReason;

    /// <summary>A fresh random key per run, like the __GENERATE__ placeholder in env.template.</summary>
    public string ApiKey { get; } = Convert.ToHexStringLower(RandomNumberGenerator.GetBytes(16));

    public string Url => _container is null
        ? throw new InvalidOperationException("Qdrant is not available; call SkipIfUnavailable first.")
        : $"http://{_container.Hostname}:{_container.GetMappedPublicPort(GrpcPort)}/";

    public async ValueTask InitializeAsync()
    {
        try
        {
            _container = new ContainerBuilder(Image)
                .WithPortBinding(GrpcPort, assignRandomHostPort: true)
                .WithPortBinding(HttpPort, assignRandomHostPort: true)
                .WithEnvironment("QDRANT__SERVICE__API_KEY", ApiKey)
                .WithEnvironment("QDRANT__TELEMETRY_DISABLED", "true")
                .WithWaitStrategy(Wait.ForUnixContainer()
                    .UntilHttpRequestIsSucceeded(request => request.ForPort(HttpPort).ForPath("/readyz")))
                .Build();
            await _container.StartAsync();
        }
        catch (DockerUnavailableException)
        {
            _skipReason = "Docker is not running. Start Docker Desktop to run the Qdrant tests.";
        }
    }

    public void SkipIfUnavailable()
    {
        if (_skipReason is not null)
        {
            Assert.Skip(_skipReason);
        }
    }

    /// <summary>Same registration as the API, pointed at this container and a collection of the test's own.</summary>
    public ServiceProvider BuildServices(
        string collectionName, int vectorSize = 4, string? apiKey = null, string? url = null) =>
        new ServiceCollection()
            .AddLogging()
            .AddQdrantKnowledgeIndex(new ConfigurationBuilder()
                .AddInMemoryCollection(new Dictionary<string, string?>
                {
                    ["Qdrant:Url"] = url ?? Url,
                    ["Qdrant:ApiKey"] = apiKey ?? ApiKey,
                    ["Qdrant:CollectionName"] = collectionName,
                    ["Qdrant:VectorSize"] = vectorSize.ToString(System.Globalization.CultureInfo.InvariantCulture),
                    ["Qdrant:RequestTimeout"] = "00:00:10",
                })
                .Build())
            .BuildServiceProvider(validateScopes: true);

    public async ValueTask DisposeAsync()
    {
        if (_container is not null)
        {
            await _container.DisposeAsync();
        }
    }
}

[CollectionDefinition(Name)]
public sealed class QdrantCollectionDefinition : ICollectionFixture<QdrantFixture>
{
    public const string Name = "Qdrant";
}
