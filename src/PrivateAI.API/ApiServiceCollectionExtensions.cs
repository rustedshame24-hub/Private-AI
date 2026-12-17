using Microsoft.AspNetCore.Cors.Infrastructure;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Options;
using Microsoft.Net.Http.Headers;
using PrivateAI.Application.Chat;

namespace PrivateAI.API;

internal static class ApiServiceCollectionExtensions
{
    /// <summary>Registers the chat use cases and their settings (validated at startup).</summary>
    public static IServiceCollection AddChatUseCases(this IServiceCollection services, IConfiguration configuration)
    {
        services.AddOptions<ChatOptions>()
            .Bind(configuration.GetSection(ChatOptions.SectionName))
            .ValidateDataAnnotations()
            .ValidateOnStart();

        // Use cases receive the plain settings object, so the Application layer needs no options library.
        services.AddSingleton(provider => provider.GetRequiredService<IOptions<ChatOptions>>().Value);
        services.AddSingleton(TimeProvider.System);
        services.TryAddSingleton<ChatActivity>(); // shared with document indexing, which waits for replies
        services.AddScoped<SendChatMessageHandler>();

        return services;
    }

    /// <summary>
    /// Lets the chat UI (another origin) call the API: only the configured origins,
    /// only the methods and header the UI uses. Everything else gets no CORS permission.
    /// </summary>
    public static IServiceCollection AddChatUiCors(this IServiceCollection services, IConfiguration configuration)
    {
        services.AddOptions<ChatUiCorsOptions>()
            .Bind(configuration.GetSection(ChatUiCorsOptions.SectionName))
            .ValidateDataAnnotations()
            .ValidateOnStart();

        services.AddCors();
        services.AddOptions<CorsOptions>()
            .Configure<IOptions<ChatUiCorsOptions>>((cors, chatUi) => cors.AddDefaultPolicy(policy => policy
                .WithOrigins([.. chatUi.Value.AllowedOrigins])
                .WithMethods(HttpMethods.Get, HttpMethods.Post, HttpMethods.Delete)
                .WithHeaders(HeaderNames.ContentType)));

        return services;
    }
}
