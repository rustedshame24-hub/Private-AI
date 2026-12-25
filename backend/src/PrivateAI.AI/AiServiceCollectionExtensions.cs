using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Diagnostics.HealthChecks;
using Microsoft.Extensions.Options;
using PrivateAI.AI.Ollama;
using PrivateAI.Chat.Application;
using PrivateAI.Knowledge.Application;

namespace PrivateAI.AI;

/// <summary>Registers the AI adapters. Called once from the API's Program.cs (the composition root).</summary>
public static class AiServiceCollectionExtensions
{
    internal const string OllamaHttpClientName = "Ollama";

    private static readonly TimeSpan HealthCheckTimeout = TimeSpan.FromSeconds(3);

    /// <summary>
    /// Registers <see cref="IChatModel"/> backed by Ollama, configured from the "Ollama" section.
    /// Invalid settings stop the application at startup instead of failing on the first chat.
    /// </summary>
    public static IServiceCollection AddOllamaChatModel(this IServiceCollection services, IConfiguration configuration)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentNullException.ThrowIfNull(configuration);

        AddOllamaOptions(services, configuration);
        services.AddHttpClient(OllamaHttpClientName, ConfigureOllamaClient)
            .AddTypedClient<IChatModel, OllamaChatModel>();

        return services;
    }

    /// <summary>
    /// Registers <see cref="ITextEmbedder"/> backed by an Ollama embedding model, configured from the
    /// "Ollama" (address, timeout) and "Embedding" (model, prefixes) sections. Validated at startup.
    /// </summary>
    public static IServiceCollection AddOllamaTextEmbedder(this IServiceCollection services, IConfiguration configuration)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentNullException.ThrowIfNull(configuration);

        AddOllamaOptions(services, configuration);
        services.AddOptions<EmbeddingOptions>()
            .Bind(configuration.GetSection(EmbeddingOptions.SectionName))
            .ValidateDataAnnotations()
            .ValidateOnStart();

        // The adapter receives the plain settings object, like the use cases do.
        services.AddSingleton(provider => provider.GetRequiredService<IOptions<EmbeddingOptions>>().Value);
        services.AddHttpClient<ITextEmbedder, OllamaTextEmbedder>(ConfigureOllamaClient);

        return services;
    }

    private static void AddOllamaOptions(IServiceCollection services, IConfiguration configuration) =>
        services.AddOptions<OllamaOptions>()
            .Bind(configuration.GetSection(OllamaOptions.SectionName))
            .ValidateDataAnnotations()
            .ValidateOnStart();

    private static void ConfigureOllamaClient(IServiceProvider serviceProvider, HttpClient client)
    {
        var options = serviceProvider.GetRequiredService<IOptions<OllamaOptions>>().Value;
        client.BaseAddress = options.BaseUrl;
        client.Timeout = options.RequestTimeout;
    }

    /// <summary>Adds an "ollama" entry to GET /health that turns unhealthy when Ollama does not answer.</summary>
    public static IHealthChecksBuilder AddOllama(this IHealthChecksBuilder builder) =>
        builder.AddCheck<OllamaHealthCheck>("ollama", HealthStatus.Unhealthy, tags: [], timeout: HealthCheckTimeout);
}
