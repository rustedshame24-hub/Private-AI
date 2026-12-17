using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Diagnostics.HealthChecks;
using PrivateAI.Application.Conversations;
using PrivateAI.Application.Knowledge;
using PrivateAI.Infrastructure.Persistence;

namespace PrivateAI.Infrastructure;

/// <summary>Registers the persistence adapters. Called once from the API's Program.cs (the composition root).</summary>
public static class InfrastructureServiceCollectionExtensions
{
    private const string ConnectionStringName = "ChatDb";

    private static readonly TimeSpan HealthCheckTimeout = TimeSpan.FromSeconds(3);

    /// <summary>
    /// Registers the application database (EF Core + PostgreSQL), <see cref="IConversationRepository"/>
    /// and <see cref="IKnowledgeDocumentRepository"/>.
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
        services.AddScoped<IConversationRepository, ConversationRepository>();
        services.AddScoped<IKnowledgeDocumentRepository, KnowledgeDocumentRepository>();
        return services;
    }

    /// <summary>Adds a "postgres" entry to GET /health that turns unhealthy when the database is unreachable.</summary>
    public static IHealthChecksBuilder AddChatDatabase(this IHealthChecksBuilder builder) =>
        builder.AddCheck<ChatDatabaseHealthCheck>("postgres", HealthStatus.Unhealthy, tags: [], timeout: HealthCheckTimeout);

    /// <summary>Creates or upgrades the chat tables to the latest migration. Safe to run repeatedly.</summary>
    public static async Task MigrateChatDatabaseAsync(this IServiceProvider services, CancellationToken cancellationToken)
    {
        await using var scope = services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<ChatDbContext>();
        await db.Database.MigrateAsync(cancellationToken);
    }
}
