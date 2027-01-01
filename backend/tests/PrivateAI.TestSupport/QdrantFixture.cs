using System.Security.Cryptography;
using DotNet.Testcontainers.Builders;
using DotNet.Testcontainers.Containers;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using PrivateAI.RAG;

namespace PrivateAI.TestSupport;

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
    /// <param name="collectionName">Collection used by this test only.</param>
    /// <param name="vectorSize">Numbers per vector.</param>
    /// <param name="apiKey">Overrides the container's key, e.g. to test a wrong one.</param>
    /// <param name="url">Overrides the container's address, e.g. to test an unreachable one.</param>
    /// <param name="configure">Extra registrations, e.g. health checks.</param>
    public ServiceProvider BuildServices(
        string collectionName,
        int vectorSize = 4,
        string? apiKey = null,
        string? url = null,
        Action<IServiceCollection>? configure = null)
    {
        var services = new ServiceCollection()
            .AddLogging()
            .AddQdrantKnowledgeIndex(new ConfigurationBuilder()
                .AddInMemoryCollection(Settings(collectionName, vectorSize, apiKey, url))
                .Build());
        configure?.Invoke(services);
        return services.BuildServiceProvider(validateScopes: true);
    }

    /// <summary>The collection for the conversations of a test, next to the one for its documents. A name has at most 40 characters.</summary>
    public static string ConversationsOf(string collectionName)
    {
        var name = $"talk_{collectionName}";
        return name.Length > 40 ? name[..40] : name;
    }

    /// <summary>The "Qdrant" settings that point the API at this container.</summary>
    public Dictionary<string, string?> Settings(string collectionName, int vectorSize = 4, string? apiKey = null, string? url = null) =>
        new()
        {
            ["Qdrant:Url"] = url ?? Url,
            ["Qdrant:ApiKey"] = apiKey ?? ApiKey,
            ["Qdrant:CollectionName"] = collectionName,
            ["Qdrant:ConversationsCollectionName"] = ConversationsOf(collectionName),
            ["Qdrant:VectorSize"] = vectorSize.ToString(System.Globalization.CultureInfo.InvariantCulture),
            ["Qdrant:RequestTimeout"] = "00:00:10",
        };

    public async ValueTask DisposeAsync()
    {
        if (_container is not null)
        {
            await _container.DisposeAsync();
        }
    }
}
