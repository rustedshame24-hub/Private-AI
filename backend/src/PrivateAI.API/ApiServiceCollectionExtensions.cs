using Microsoft.AspNetCore.Cors.Infrastructure;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Diagnostics.HealthChecks;
using Microsoft.Extensions.Options;
using Microsoft.Net.Http.Headers;
using PrivateAI.API.Chat;
using PrivateAI.API.Sources;
using PrivateAI.Chat.Application;
using PrivateAI.Chat.Application.ListConversations;
using PrivateAI.Chat.Application.SendChatMessage;
using PrivateAI.Chat.Application.Sources;
using PrivateAI.Infrastructure.Customers;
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
    public static IServiceCollection AddChatUseCases(
        this IServiceCollection services, IConfiguration configuration, CustomerSettings customer)
    {
        services.AddOptions<ChatOptions>()
            .Bind(configuration.GetSection(ChatOptions.SectionName))
            .Configure(options => Apply(customer, options))
            .ValidateDataAnnotations()
            .ValidateOnStart();

        // Use cases receive the plain settings object, so the Application layer needs no options library.
        services.AddSingleton(provider => provider.GetRequiredService<IOptions<ChatOptions>>().Value);
        services.AddSingleton(TimeProvider.System);
        services.TryAddSingleton<ChatActivity>(); // shared with document indexing, which waits for replies
        services.AddScoped<IAnswerSource, ChatSource>();
        services.AddScoped<IAnswerSource, DocumentsSource>();
        services.AddSingleton(customer.Sources);
        services.AddScoped<AnswerSources>(); // these two, and those the other modules register
        services.AddScoped<ReplyRequests>();
        services.AddScoped<AnswerSourcePicker>();
        services.AddSingleton<IToolRunLog, ToolRunLog>();
        services.AddSingleton<ToolRunner>();
        services.AddScoped<IInputValidator<SendChatMessageCommand>, SendChatMessageValidator>();
        services.AddSingleton<IInputValidator<ListConversationsQuery>, ListConversationsValidator>();

        return services;
    }

    /// <summary>
    /// Registers the answer sources Absensi and Karyawan with their tools, the daily cache behind them, and their
    /// settings (validated at startup). The HR
    /// system itself and the cache's store are registered by AddHrAttendanceApi.
    /// </summary>
    public static IServiceCollection AddAttendanceUseCases(
        this IServiceCollection services, IConfiguration configuration, CustomerSettings customer)
    {
        services.AddOptions<AttendanceOptions>()
            .Bind(configuration.GetSection(AttendanceOptions.SectionName))
            .Configure(options => options.LateAfter = customer.LateAfter ?? options.LateAfter)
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
        services.AddScoped(provider => new EmployeeToolbox(
            provider.GetRequiredService<EmployeeService>(),
            provider.GetRequiredService<AttendanceOptions>(),
            attendanceIsOffered: !provider.GetRequiredService<AnswerSourceSettings>().TurnedOff.Contains(BuiltInSources.Attendance)));
        services.AddScoped<IAnswerSource, AttendanceSource>();
        services.AddScoped<IAnswerSource, EmployeesSource>();

        return services;
    }

    /// <summary>The customer's models replace the environment's as a whole: configuration would merge the lists by position.</summary>
    private static void Apply(CustomerSettings customer, ChatOptions options)
    {
        options.SystemPrompt = customer.SystemPrompt;
        if (customer.Models is { } models)
        {
            options.DefaultModel = models.Default;
            options.AllowedModels = [.. models.Allowed];
            options.ModelsWithThinkingOff = [.. models.ThinkingOff];
        }
    }

    /// <summary>Stops the start when two answer sources clash, such as a connector file with a built-in source's id.</summary>
    /// <exception cref="InvalidOperationException">Two sources share an id or a name.</exception>
    public static void CheckAnswerSources(this IServiceProvider services)
    {
        using var scope = services.CreateScope();
        _ = scope.ServiceProvider.GetRequiredService<AnswerSources>();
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
