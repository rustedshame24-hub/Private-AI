using Microsoft.AspNetCore.Cors.Infrastructure;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Diagnostics.HealthChecks;
using Microsoft.Extensions.Options;
using Microsoft.Net.Http.Headers;
using PrivateAI.API.Sources;
using PrivateAI.Chat.Application;
using PrivateAI.Chat.Application.ListConversations;
using PrivateAI.Chat.Application.SendChatMessage;
using PrivateAI.SharedKernel.Chat;
using PrivateAI.SharedKernel.Messaging;
using PrivateAI.Sources.Attendance;
using PrivateAI.Sources.Connectors;
using PrivateAI.Sources.Employees;
using PrivateAI.Sources.Snapshots;

namespace PrivateAI.API;

internal static class ApiServiceCollectionExtensions
{
    /// <summary>
    /// Registers what the chat use cases need: their settings (validated at startup), input rules and shared services.
    /// The handlers are registered with the mediator.
    /// </summary>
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
        services.TryAddSingleton<IConnectorRegistry>(NoConnectors.Instance); // AddConnectors registers the configured ones
        services.AddScoped<ReplyRequests>();
        services.AddScoped(provider => new AnswerSourcePicker(
            provider.GetRequiredService<IChatModel>(),
            provider.GetRequiredService<ChatOptions>(),
            provider.GetRequiredService<IConnectorRegistry>().Sources));
        services.AddSingleton<IInputValidator<SendChatMessageCommand>, SendChatMessageValidator>();
        services.AddSingleton<IInputValidator<ListConversationsQuery>, ListConversationsValidator>();

        return services;
    }

    /// <summary>
    /// Registers the attendance tools the chat offers with useAttendance, the employee tools it offers with
    /// useEmployees and the daily cache of employees behind them, and their settings (validated at startup). The HR
    /// system itself and the cache's store are registered by AddHrAttendanceApi.
    /// </summary>
    public static IServiceCollection AddAttendanceUseCases(this IServiceCollection services, IConfiguration configuration)
    {
        services.AddOptions<AttendanceOptions>()
            .Bind(configuration.GetSection(AttendanceOptions.SectionName))
            .ValidateDataAnnotations()
            .ValidateOnStart();

        services.AddOptions<SnapshotOptions>()
            .Bind(configuration.GetSection(SnapshotOptions.SectionName))
            .ValidateDataAnnotations()
            .ValidateOnStart();

        services.AddSingleton(provider => provider.GetRequiredService<IOptions<AttendanceOptions>>().Value);
        services.AddSingleton(provider => provider.GetRequiredService<IOptions<SnapshotOptions>>().Value);
        services.AddSingleton<SnapshotCache>(); // one for the application: it keeps which sources failed, and when
        services.AddScoped<EmployeeService>();
        services.AddScoped<AttendanceService>();
        services.AddScoped<AttendanceToolbox>();
        services.AddScoped<EmployeeToolbox>();

        return services;
    }

    /// <summary>
    /// Reaches every connector once at the start and logs its state. Call after AddConnectors, which registers the
    /// <see cref="ConnectorRegistry"/>.
    /// </summary>
    public static IServiceCollection AddConnectorStartup(this IServiceCollection services) =>
        services.AddHostedService<ConnectorStartup>();

    /// <summary>Adds a "connectors" entry to GET /health: degraded (still HTTP 200) while a connector is not connected.</summary>
    public static IHealthChecksBuilder AddConnectors(this IHealthChecksBuilder builder) =>
        builder.AddCheck<ConnectorsHealthCheck>("connectors", HealthStatus.Degraded, tags: []);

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
