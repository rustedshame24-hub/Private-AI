using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Diagnostics.HealthChecks;
using Microsoft.Extensions.Options;
using PrivateAI.Chat.Application;
using PrivateAI.Infrastructure.Connectors;
using PrivateAI.Infrastructure.HrApi;
using PrivateAI.Infrastructure.Persistence;
using PrivateAI.Infrastructure.Persistence.Logs;
using PrivateAI.Infrastructure.Snapshots;
using PrivateAI.Knowledge.Application;
using PrivateAI.SharedKernel.Chat;
using PrivateAI.SharedKernel.Identity;
using PrivateAI.Sources.Attendance;
using PrivateAI.Sources.Connectors;
using PrivateAI.Sources.Connectors.Rest;
using PrivateAI.Sources.Snapshots;

namespace PrivateAI.Infrastructure;

/// <summary>Registers the persistence and HR system adapters. Called once from the API's Program.cs (the composition root).</summary>
public static class InfrastructureServiceCollectionExtensions
{
    private const string ConnectionStringName = "ChatDb";
    private const string HrApiKeyHeader = "X-Api-Key";

    private static readonly TimeSpan HealthCheckTimeout = TimeSpan.FromSeconds(3);

    /// <summary>
    /// Registers the application database (EF Core + PostgreSQL) and what the modules reach it with: a repository to load
    /// and change, a unit of work to save, and a read-only repository for queries.
    /// A missing connection string stops the application at startup with instructions.
    /// </summary>
    public static IServiceCollection AddChatDatabase(this IServiceCollection services, IConfiguration configuration)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentNullException.ThrowIfNull(configuration);

        var connectionString = configuration.GetConnectionString(ConnectionStringName);
        if (string.IsNullOrWhiteSpace(connectionString))
        {
            throw new InvalidOperationException(
                $"Connection string 'ConnectionStrings:{ConnectionStringName}' is missing. For local development run " +
                "scripts/set-api-secrets.ps1, which copies it from infrastructure/.env into .NET user-secrets.");
        }

        services.AddDbContext<ChatDbContext>(options => options.UseNpgsql(connectionString));
        services.AddDbContextFactory<LogsDbContext>(options => LogsDbContext.Use(options, connectionString));
        services.AddScoped<IConversationRepository, ConversationRepository>();
        services.AddScoped<IConversationReadOnlyRepository, ConversationReadOnlyRepository>();
        services.AddScoped<IChatUnitOfWork, ChatUnitOfWork>();
        services.AddScoped<IKnowledgeDocumentRepository, KnowledgeDocumentRepository>();
        services.AddScoped<IKnowledgeDocumentReadOnlyRepository, KnowledgeDocumentReadOnlyRepository>();
        services.AddScoped<IKnowledgeUnitOfWork, KnowledgeUnitOfWork>();
        return services;
    }

    /// <summary>
    /// Registers the diagnostic log: every tool call and every call to a customer's system, as a row of the tables in the
    /// schema "logs". The rows wait in a <see cref="LogBuffer"/>, which the host saves to the <see cref="ILogStore"/>.
    /// Call with AddChatDatabase.
    /// </summary>
    /// <param name="configurationVersion">The version the customer's folder gives itself, kept with every tool call.</param>
    public static IServiceCollection AddDiagnosticLog(this IServiceCollection services, string configurationVersion)
    {
        ArgumentNullException.ThrowIfNull(services);

        services.TryAddSingleton(TimeProvider.System);
        services.AddSingleton(_ => new LogBuffer());
        services.AddSingleton<ILogStore, LogStore>();
        services.AddSingleton<IConnectorCallLog, StoredConnectorCallLog>();
        services.AddScoped<IToolRunLog>(provider => new StoredToolRunLog(
            provider.GetRequiredService<LogBuffer>(),
            provider.GetRequiredService<ICurrentUser>(),
            configurationVersion,
            provider.GetRequiredService<TimeProvider>()));
        return services;
    }

    /// <summary>
    /// Registers <see cref="IAttendanceFeed"/> and <see cref="IEmployeeFeed"/> backed by
    /// the HR system's API, configured from the "HrApi" section (address, key and timeout). Invalid settings stop the
    /// application at startup.
    /// </summary>
    public static IServiceCollection AddHrAttendanceApi(this IServiceCollection services, IConfiguration configuration)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentNullException.ThrowIfNull(configuration);

        services.AddOptions<HrApiOptions>()
            .Bind(configuration.GetSection(HrApiOptions.SectionName))
            .ValidateDataAnnotations()
            .ValidateOnStart();
        services.AddHttpClient<IAttendanceFeed, HrApiAttendanceFeed>(ConfigureHrClient);
        services.AddHttpClient<IEmployeeFeed, HrApiEmployeeFeed>(ConfigureHrClient);

        return services;
    }

    /// <summary>
    /// Registers the <see cref="SnapshotCache"/> that keeps a day's copy of the rows other systems give, in memory, with
    /// its settings from the "Snapshots" section (validated at startup).
    /// </summary>
    public static IServiceCollection AddDailySnapshots(this IServiceCollection services, IConfiguration configuration)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentNullException.ThrowIfNull(configuration);

        services.AddOptions<SnapshotOptions>()
            .Bind(configuration.GetSection(SnapshotOptions.SectionName))
            .ValidateDataAnnotations()
            .ValidateOnStart();
        services.AddSingleton(provider => provider.GetRequiredService<IOptions<SnapshotOptions>>().Value);
        services.AddSingleton<ISnapshotStore, InMemorySnapshotStore>();
        services.AddSingleton<SnapshotCache>(); // one for the application: it keeps which sources failed, and when

        return services;
    }

    /// <summary>
    /// Registers the customer's connectors as answer sources, reached over MCP or a REST API. The systems themselves are
    /// only reached later, so one that is down does not stop the start. Call with AddDailySnapshots, which keeps the rows
    /// of a REST API.
    /// </summary>
    /// <param name="turnedOff">
    /// Those the customer turned off: never reached. They are registered as answer sources all the same, so the answers
    /// given from them before keep their name.
    /// </param>
    public static IServiceCollection AddConnectors(
        this IServiceCollection services, IReadOnlyList<ConnectorDefinition> definitions, IReadOnlySet<SourceId> turnedOff)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentNullException.ThrowIfNull(definitions);
        ArgumentNullException.ThrowIfNull(turnedOff);

        services.AddHttpClient(McpToolServerFactory.HttpClientName);
        // Redirects would send the key, which is in a header of the system's own, to an address nobody configured.
        services.AddHttpClient(RestRowFeed.HttpClientName)
            .ConfigurePrimaryHttpMessageHandler(() => new SocketsHttpHandler { AllowAutoRedirect = false });
        services.TryAddSingleton(TimeProvider.System);
        services.AddSingleton<IRemoteToolServerFactory, McpToolServerFactory>();
        services.AddSingleton<IRestRowFeed, RestRowFeed>();
        services.AddSingleton(provider => new ConnectorRegistry(
            [.. definitions.Where(definition => !turnedOff.Contains(definition.SourceId))],
            provider.GetRequiredService<IRemoteToolServerFactory>(),
            provider.GetRequiredService<IRestRowFeed>(),
            provider.GetRequiredService<SnapshotCache>(),
            provider.GetRequiredService<IConnectorCallLog>(),
            provider.GetRequiredService<TimeProvider>()));
        foreach (var definition in definitions)
        {
            services.AddSingleton<IAnswerSource>(provider => new ConnectorAnswerSource(
                definition.Source,
                (offered, cancellationToken) => provider.GetRequiredService<ConnectorRegistry>().ToolboxAsync(definition.Id, offered, cancellationToken)));
        }

        return services;
    }

    private static void ConfigureHrClient(IServiceProvider provider, HttpClient client)
    {
        var options = provider.GetRequiredService<IOptions<HrApiOptions>>().Value;
        client.BaseAddress = options.BaseUrl;
        client.Timeout = options.RequestTimeout;
        if (!string.IsNullOrWhiteSpace(options.ApiKey))
        {
            client.DefaultRequestHeaders.Add(HrApiKeyHeader, options.ApiKey);
        }
    }

    /// <summary>Adds a "postgres" entry to GET /health that turns unhealthy when the database is unreachable.</summary>
    public static IHealthChecksBuilder AddChatDatabase(this IHealthChecksBuilder builder) =>
        builder.AddCheck<ChatDatabaseHealthCheck>("postgres", HealthStatus.Unhealthy, tags: [], timeout: HealthCheckTimeout);

    /// <summary>Creates or upgrades every table, those of the diagnostic log too, to the latest migration. Safe to run repeatedly.</summary>
    public static async Task MigrateChatDatabaseAsync(this IServiceProvider services, CancellationToken cancellationToken)
    {
        await using var scope = services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<ChatDbContext>();
        await db.Database.MigrateAsync(cancellationToken);

        await using var logs = await scope.ServiceProvider.GetRequiredService<IDbContextFactory<LogsDbContext>>().CreateDbContextAsync(cancellationToken);
        await logs.Database.MigrateAsync(cancellationToken);
    }
}
