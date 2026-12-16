using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Diagnostics.HealthChecks;
using Microsoft.Extensions.Options;
using PrivateAI.AI.Ollama;
using PrivateAI.Application.Chat;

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

        services.AddOptions<OllamaOptions>()
            .Bind(configuration.GetSection(OllamaOptions.SectionName))
            .ValidateDataAnnotations()
            .ValidateOnStart();

        services.AddHttpClient(OllamaHttpClientName, static (serviceProvider, client) =>
            {
                var options = serviceProvider.GetRequiredService<IOptions<OllamaOptions>>().Value;
                client.BaseAddress = options.BaseUrl;
                client.Timeout = options.RequestTimeout;
            })
            .AddTypedClient<IChatModel, OllamaChatModel>();

        return services;
    }

    /// <summary>Adds an "ollama" entry to GET /health that turns unhealthy when Ollama does not answer.</summary>
    public static IHealthChecksBuilder AddOllama(this IHealthChecksBuilder builder) =>
        builder.AddCheck<OllamaHealthCheck>("ollama", HealthStatus.Unhealthy, tags: [], timeout: HealthCheckTimeout);
}
