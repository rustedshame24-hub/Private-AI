using DotNet.Testcontainers.Builders;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using PrivateAI.Infrastructure;
using Testcontainers.PostgreSql;

namespace PrivateAI.IntegrationTests.Persistence;

/// <summary>
/// Starts a throwaway PostgreSQL in Docker (same image as docker-compose), applies the migrations,
/// and wires the services exactly like the API does. Shared by every test in the collection and
/// removed when they finish, so tests never touch the real chat history.
/// </summary>
public sealed class PostgresFixture : IAsyncLifetime
{
    private const string Image = "postgres:18.7";

    private PostgreSqlContainer? _container;
    private ServiceProvider? _services;
    private string? _skipReason;

    public IServiceProvider Services =>
        _services ?? throw new InvalidOperationException("PostgreSQL is not available; call SkipIfUnavailable first.");

    public string ConnectionString =>
        _container?.GetConnectionString() ?? throw new InvalidOperationException("PostgreSQL is not available.");

    public async ValueTask InitializeAsync()
    {
        try
        {
            _container = new PostgreSqlBuilder(Image).Build();
            await _container.StartAsync();
        }
        catch (DockerUnavailableException)
        {
            _skipReason = "Docker is not running. Start Docker Desktop to run the database tests.";
            return;
        }

        _services = BuildServices(ConnectionString);
        await _services.MigrateChatDatabaseAsync(CancellationToken.None);
    }

    public void SkipIfUnavailable()
    {
        if (_skipReason is not null)
        {
            Assert.Skip(_skipReason);
        }
    }

    /// <summary>Same registrations as the API's Program.cs, pointed at the given database.</summary>
    public static ServiceProvider BuildServices(string connectionString)
    {
        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?> { ["ConnectionStrings:ChatDb"] = connectionString })
            .Build();

        var services = new ServiceCollection().AddLogging().AddChatDatabase(configuration);
        services.AddHealthChecks().AddChatDatabase();
        return services.BuildServiceProvider(validateScopes: true);
    }

    public async ValueTask DisposeAsync()
    {
        if (_services is not null)
        {
            await _services.DisposeAsync();
        }

        if (_container is not null)
        {
            await _container.DisposeAsync();
        }
    }
}

[CollectionDefinition(Name)]
public sealed class PostgresCollectionDefinition : ICollectionFixture<PostgresFixture>
{
    public const string Name = "PostgreSQL";
}
