using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Options;
using PrivateAI.Knowledge.Application;
using PrivateAI.SharedKernel.Chat;

namespace PrivateAI.API.Knowledge;

internal static class KnowledgeServiceCollectionExtensions
{
    /// <summary>
    /// Registers the knowledge base use cases, their settings (validated at startup), and the background
    /// worker that processes uploaded documents. The adapters come from the AI, RAG and Infrastructure projects.
    /// </summary>
    public static IServiceCollection AddKnowledgeUseCases(this IServiceCollection services, IConfiguration configuration)
    {
        services.AddOptions<KnowledgeOptions>()
            .Bind(configuration.GetSection(KnowledgeOptions.SectionName))
            .ValidateDataAnnotations()
            .ValidateOnStart();

        // Use cases receive the plain settings object, so the Application layer needs no options library.
        services.AddSingleton(provider => provider.GetRequiredService<IOptions<KnowledgeOptions>>().Value);
        services.TryAddSingleton(TimeProvider.System);
        services.TryAddSingleton<ChatActivity>(); // indexing waits while a chat reply is being written
        services.AddScoped<UploadDocumentHandler>();
        services.AddScoped<ProcessDocumentHandler>();
        services.AddScoped<DeleteDocumentHandler>();
        services.AddScoped<SearchKnowledgeHandler>();

        services.AddSingleton<DocumentProcessingChannel>();
        services.AddSingleton<IDocumentProcessingScheduler>(provider => provider.GetRequiredService<DocumentProcessingChannel>());
        services.AddHostedService<DocumentProcessingWorker>();

        return services;
    }
}
