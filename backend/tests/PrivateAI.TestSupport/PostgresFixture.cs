using DotNet.Testcontainers.Builders;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;
using PrivateAI.Infrastructure;
using PrivateAI.SharedKernel.Identity;
using Testcontainers.PostgreSql;

namespace PrivateAI.TestSupport;

/// <summary>
/// Starts a throwaway PostgreSQL in Docker (same image as docker-compose), applies the migrations,
/// and wires the services exactly like the API does. Shared by every test in the collection and
/// removed when they finish, so tests never touch the real chat history.
/// </summary>
public sealed class PostgresFixture : IAsyncLifetime
{
    private const string Image = "postgres:18.7";

    /// <summary>An empty, migrated database that <see cref="CreateIsolatedDatabaseAsync"/> copies.</summary>
    private const string TemplateDatabase = "migrated_template";

    /// <summary>
    /// PostgreSQL's own 100 is not enough for a full run: every test database has a connection pool of its own, which
    /// keeps its connections open for minutes after its test is done.
    /// </summary>
    private const string MaxConnections = "max_connections=300";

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
            _container = new PostgreSqlBuilder(Image).WithCommand("-c", MaxConnections).Build();
            await _container.StartAsync();
        }
        catch (DockerUnavailableException)
        {
            _skipReason = "Docker is not running. Start Docker Desktop to run the database tests.";
            return;
        }

        _services = BuildServices(ConnectionString);
        await _services.MigrateChatDatabaseAsync(CancellationToken.None);
        await CreateTemplateDatabaseAsync();
    }

    public void SkipIfUnavailable()
    {
        if (_skipReason is not null)
        {
            Assert.Skip(_skipReason);
        }
    }

    /// <summary>
    /// A new empty database with every migration applied, for one test only. Use it when the code under test
    /// reads a whole table: the API's document worker resumes every document left processing when it starts,
    /// so documents other tests left in the shared database would be indexed into this test's Qdrant
    /// collection and appear in its search results, depending on the order the tests happen to run in.
    /// </summary>
    /// <returns>The new database's connection string, or <c>null</c> when Docker is not running (the test skips itself).</returns>
    public async Task<string?> CreateIsolatedDatabaseAsync(CancellationToken cancellationToken)
    {
        if (_skipReason is not null)
        {
            return null;
        }

        // Copying the template is much faster than running the migrations for every test.
        var name = $"test_{Guid.NewGuid():N}";
        await ExecuteAsync($"CREATE DATABASE {name} TEMPLATE {TemplateDatabase}", cancellationToken);
        return ConnectionStringFor(name);
    }

    private async Task CreateTemplateDatabaseAsync()
    {
        await ExecuteAsync($"CREATE DATABASE {TemplateDatabase}", CancellationToken.None);

        // PostgreSQL copies a template only while nobody is connected to it, so no pooled connection may stay open.
        var connectionString = new NpgsqlConnectionStringBuilder(ConnectionStringFor(TemplateDatabase)) { Pooling = false }.ConnectionString;
        await using var services = BuildServices(connectionString);
        await services.MigrateChatDatabaseAsync(CancellationToken.None);
    }

    /// <summary>Runs a statement on the shared database; used for CREATE DATABASE, which cannot run in a transaction.</summary>
    private async Task ExecuteAsync(string sql, CancellationToken cancellationToken)
    {
        // Database names are identifiers, which cannot be query parameters. Every name here is a constant or GUID hex.
        await using var connection = new NpgsqlConnection(ConnectionString);
        await connection.OpenAsync(cancellationToken);
        await using var command = new NpgsqlCommand(sql, connection);
        await command.ExecuteNonQueryAsync(cancellationToken);
    }

    private string ConnectionStringFor(string database) =>
        new NpgsqlConnectionStringBuilder(ConnectionString) { Database = database }.ConnectionString;

    /// <summary>Same registrations as the API's Program.cs, pointed at the given database.</summary>
    /// <param name="connectionString">The database.</param>
    /// <param name="user">Whose data is seen; the built-in user when null.</param>
    public static ServiceProvider BuildServices(string connectionString, ICurrentUser? user = null)
    {
        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?> { ["ConnectionStrings:ChatDb"] = connectionString })
            .Build();

        var services = new ServiceCollection().AddLogging().AddSingleton(user ?? FixedUser.BuiltIn).AddChatDatabase(configuration);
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
