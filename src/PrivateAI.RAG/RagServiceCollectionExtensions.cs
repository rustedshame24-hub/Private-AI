using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using PrivateAI.Application.Knowledge;
using PrivateAI.RAG.Qdrant;
using Qdrant.Client;

namespace PrivateAI.RAG;

/// <summary>Registers the knowledge base adapters. Called once from the API's Program.cs (the composition root).</summary>
public static class RagServiceCollectionExtensions
{
    /// <summary>
    /// Registers <see cref="IKnowledgeIndex"/> on Qdrant, configured from the "Qdrant" section (API key from
    /// user-secrets). Invalid or missing settings stop the application at startup.
    /// </summary>
    public static IServiceCollection AddQdrantKnowledgeIndex(this IServiceCollection services, IConfiguration configuration)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentNullException.ThrowIfNull(configuration);

        services.AddOptions<QdrantOptions>()
            .Bind(configuration.GetSection(QdrantOptions.SectionName))
            .ValidateDataAnnotations()
            .ValidateOnStart();

        // One client for the whole application: it keeps a single HTTP/2 connection open to Qdrant.
        services.AddSingleton(provider =>
        {
            var options = provider.GetRequiredService<IOptions<QdrantOptions>>().Value;
            return new QdrantClient(options.Url, options.ApiKey, options.RequestTimeout, provider.GetRequiredService<ILoggerFactory>());
        });
        services.AddSingleton<IKnowledgeIndex>(provider => new QdrantKnowledgeIndex(
            provider.GetRequiredService<QdrantClient>(),
            provider.GetRequiredService<IOptions<QdrantOptions>>().Value,
            provider.GetRequiredService<ILogger<QdrantKnowledgeIndex>>()));

        return services;
    }
}
