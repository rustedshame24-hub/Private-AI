using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Options;
using PrivateAI.Knowledge.Application;
using PrivateAI.Knowledge.Application.ListDocuments;
using PrivateAI.Knowledge.Application.SearchKnowledge;
using PrivateAI.Knowledge.Application.UploadDocument;
using PrivateAI.SharedKernel.Chat;
using PrivateAI.SharedKernel.Messaging;

namespace PrivateAI.API.Knowledge;

internal static class KnowledgeServiceCollectionExtensions
{
    /// <summary>
    /// Registers what the knowledge base use cases need: their settings (validated at startup), input rules and shared
    /// services, and the background worker that processes uploaded documents. The handlers are registered with the
    /// mediator; the adapters come from the AI, RAG and Infrastructure projects.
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
        services.AddScoped<PassageSearch>();
        services.AddScoped<DocumentIndexer>();
        services.AddSingleton<IndexProgress>();
        services.AddSingleton<IInputValidator<UploadDocumentCommand>, UploadDocumentValidator>();
        services.AddSingleton<IInputValidator<ListDocumentsQuery>, ListDocumentsValidator>();
        services.AddSingleton<IInputValidator<SearchKnowledgeQuery>, SearchKnowledgeValidator>();

        services.AddSingleton<DocumentProcessingChannel>();
        services.AddSingleton<IDocumentProcessingScheduler>(provider => provider.GetRequiredService<DocumentProcessingChannel>());
        services.AddHostedService<DocumentProcessingWorker>();

        return services;
    }
}
