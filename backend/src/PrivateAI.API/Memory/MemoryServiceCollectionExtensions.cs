using Microsoft.Extensions.Options;
using PrivateAI.Memory.Application;
using PrivateAI.SharedKernel.Chat;

namespace PrivateAI.API.Memory;

internal static class MemoryServiceCollectionExtensions
{
    /// <summary>Registers the answer source "Percakapan lama" with its settings. The index it searches comes with the RAG adapter.</summary>
    public static IServiceCollection AddEarlierConversations(this IServiceCollection services, IConfiguration configuration)
    {
        services.AddOptions<MemoryOptions>()
            .Bind(configuration.GetSection(MemoryOptions.SectionName))
            .ValidateDataAnnotations()
            .ValidateOnStart();
        services.AddSingleton(provider => provider.GetRequiredService<IOptions<MemoryOptions>>().Value);
        services.AddScoped<ConversationSearch>();
        services.AddScoped<IAnswerSource, EarlierConversationsSource>();
        return services;
    }
}
