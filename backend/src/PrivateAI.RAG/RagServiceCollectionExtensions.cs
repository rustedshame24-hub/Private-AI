using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Diagnostics.HealthChecks;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using PrivateAI.Application.Knowledge;
using PrivateAI.RAG.Chunking;
using PrivateAI.RAG.Extraction;
using PrivateAI.RAG.Qdrant;
using Qdrant.Client;

namespace PrivateAI.RAG;

/// <summary>Registers the knowledge base adapters. Called once from the API's Program.cs (the composition root).</summary>
public static class RagServiceCollectionExtensions
{
    // Same as the Ollama and PostgreSQL checks: /health must answer quickly even when a service hangs.
    private static readonly TimeSpan HealthCheckTimeout = TimeSpan.FromSeconds(3);

    /// <summary>
    /// Registers <see cref="IDocumentTextExtractor"/> (PDF, DOCX, TXT and Markdown readers) and
    /// <see cref="ITextChunker"/>, configured from "Knowledge:Chunking". Invalid settings stop the application at startup.
    /// </summary>
    public static IServiceCollection AddDocumentTextProcessing(this IServiceCollection services, IConfiguration configuration)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentNullException.ThrowIfNull(configuration);

        services.AddOptions<TextChunkerOptions>()
            .Bind(configuration.GetSection(TextChunkerOptions.SectionName))
            .ValidateDataAnnotations()
            .ValidateOnStart();

        // Readers and chunker hold no state, so one instance of each serves every request.
        services.AddSingleton<IFormatTextReader>(new PdfTextReader());
        services.AddSingleton<IFormatTextReader>(new WordTextReader());
        services.AddSingleton<IFormatTextReader>(new PlainTextReader());
        services.AddSingleton<IDocumentTextExtractor, DocumentTextExtractor>();
        services.AddSingleton<ITextChunker>(provider =>
            new TextChunker(provider.GetRequiredService<IOptions<TextChunkerOptions>>().Value));

        return services;
    }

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

    /// <summary>Adds Qdrant to GET /health. Needs <see cref="AddQdrantKnowledgeIndex"/>.</summary>
    public static IHealthChecksBuilder AddQdrant(this IHealthChecksBuilder builder)
    {
        ArgumentNullException.ThrowIfNull(builder);

        builder.Services.AddSingleton(provider => new QdrantHealthCheck(
            provider.GetRequiredService<QdrantClient>(), provider.GetRequiredService<IOptions<QdrantOptions>>().Value));
        return builder.AddCheck<QdrantHealthCheck>("qdrant", HealthStatus.Unhealthy, tags: [], timeout: HealthCheckTimeout);
    }
}
