using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Hosting.Server;
using Microsoft.AspNetCore.Hosting.Server.Features;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Npgsql;
using PrivateAI.API.Sources;
using PrivateAI.Chat.Application;
using PrivateAI.Chat.Domain;
using PrivateAI.IntegrationTests.Persistence;
using PrivateAI.SharedKernel.Tools;
using PrivateAI.TestSupport;

namespace PrivateAI.IntegrationTests.Api;

/// <summary>
/// One id per question (design R2d, section 4): in every line of the log, in the response, with the saved answer, and in
/// what the customer's system is asked. The customer's system is a real web server here, as .NET only adds the id to
/// requests that go over the network.
/// </summary>
[Collection(PostgresCollectionDefinition.Name)]
public sealed class TraceIdApiTests(PostgresFixture postgres) : IAsyncLifetime
{
    private const string Header = "X-Trace-Id";

    private static readonly GenerationStats Stats = new(promptTokens: 400, completionTokens: 10, duration: TimeSpan.FromSeconds(1));

    private readonly TestCustomer _customer = new TestCustomer()
        .WithConnector("gudang.json", RestConnectorApiTests.ConnectorFile)
        .WithPrompt("gudang-instructions.md", "Look up goods with daftar_barang.")
        .WithPrompt("gudang-help.md", "Goods can be asked by shelf.");

    private readonly LinesWithTheirId _log = new();

    private Warehouse _system = null!;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public async ValueTask InitializeAsync() => _system = await Warehouse.StartAsync(Ct);

    public async ValueTask DisposeAsync()
    {
        _customer.Dispose();
        await _system.DisposeAsync();
    }

    [Fact]
    public async Task The_log_the_response_the_saved_answer_and_the_customers_system_have_the_same_id()
    {
        postgres.SkipIfUnavailable();
        await using var api = CreateApi(ScriptedChatModel.Rounds(Asks("A"), Says("Hanya kardus.")));
        using var client = api.CreateClient();
        _log.Clear();

        using var response = await client.PostAsJsonAsync("/api/chat", new { message = "barang di rak A?", source = "gudang" }, Ct);

        var events = Sse.Parse(await response.Content.ReadAsStringAsync(Ct));
        var id = Assert.Single(response.Headers.GetValues(Header));
        Assert.Matches("^[0-9a-f]{32}$", id);

        Assert.Contains(_log.Lines, line => line.Message.StartsWith("Tool gudang/daftar_barang", StringComparison.Ordinal));
        Assert.Contains(_log.Lines, line => line.Message.StartsWith("Connector gudang: api/barang gave 2 rows", StringComparison.Ordinal));
        Assert.All(_log.Lines, line => Assert.Equal((id, line.Message), (line.TraceId, line.Message)));

        var asked = Assert.Single(_system.TraceParents);
        Assert.StartsWith($"00-{id}-", asked, StringComparison.Ordinal);

        var conversation = events[0].Data.GetProperty("conversationId").GetGuid();
        Assert.Equal([null, id], await SavedIdsAsync(conversation));
    }

    [Fact]
    public async Task Every_question_has_an_id_of_its_own()
    {
        postgres.SkipIfUnavailable();
        await using var api = CreateApi(ScriptedChatModel.Replying(Stats, "Halo!"));
        using var client = api.CreateClient();

        using var first = await client.PostAsJsonAsync("/api/chat", new { message = "halo", source = "chat" }, Ct);
        using var second = await client.PostAsJsonAsync("/api/chat", new { message = "halo", source = "chat" }, Ct);

        Assert.NotEqual(first.Headers.GetValues(Header).Single(), second.Headers.GetValues(Header).Single());
    }

    /// <summary>The answers people ask about are the ones that went wrong.</summary>
    [Fact]
    public async Task A_question_that_fails_has_one_as_well()
    {
        postgres.SkipIfUnavailable();
        await using var api = CreateApi(ScriptedChatModel.Failing(new ChatModelException(ChatModelError.Unavailable, "The model is down.")));
        using var client = api.CreateClient();
        _log.Clear();

        using var response = await client.PostAsJsonAsync("/api/chat", new { message = "halo" }, Ct);

        Assert.Equal(HttpStatusCode.ServiceUnavailable, response.StatusCode);
        var id = Assert.Single(response.Headers.GetValues(Header));
        var problem = await response.Content.ReadFromJsonAsync<JsonElement>(Ct);
        Assert.Contains(id, problem.GetProperty("traceId").GetString(), StringComparison.Ordinal);
        Assert.Contains(_log.Lines, line => line.TraceId == id && line.Message.StartsWith("Request failed with 503", StringComparison.Ordinal));
    }

    /// <summary>By then the response has started, so the log line is the only thing that says what went wrong.</summary>
    [Fact]
    public async Task An_answer_that_breaks_off_is_logged_with_the_id_the_response_began_with()
    {
        postgres.SkipIfUnavailable();
        await using var api = CreateApi(ScriptedChatModel.Failing(new ChatModelException(ChatModelError.Failed, "The model stopped."), "Ha"));
        using var client = api.CreateClient();
        _log.Clear();

        using var response = await client.PostAsJsonAsync("/api/chat", new { message = "halo", source = "chat" }, Ct);
        var body = await response.Content.ReadAsStringAsync(Ct);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Contains("event: error", body, StringComparison.Ordinal);
        var id = Assert.Single(response.Headers.GetValues(Header));
        Assert.Contains(_log.Lines, line => line.TraceId == id && line.Message.EndsWith("failed while streaming", StringComparison.Ordinal));
    }

    private static IReadOnlyList<ChatStreamUpdate> Says(string text) => [new ChatTextDelta(text), new ChatCompleted(Stats)];

    private static IReadOnlyList<ChatStreamUpdate> Asks(string shelf) =>
        [new ChatToolCallRequested(new ChatToolCall("daftar_barang", new Dictionary<string, string> { ["rak"] = shelf })), new ChatCompleted(Stats)];

    /// <summary>The ids of a conversation's messages, in order.</summary>
    private async Task<List<string?>> SavedIdsAsync(Guid conversation)
    {
        await using var connection = new NpgsqlConnection(postgres.ConnectionString);
        await connection.OpenAsync(Ct);
        await using var command = new NpgsqlCommand("SELECT trace_id FROM messages WHERE conversation_id = @id ORDER BY sequence", connection);
        command.Parameters.AddWithValue("id", conversation);
        await using var reader = await command.ExecuteReaderAsync(Ct);
        var ids = new List<string?>();
        while (await reader.ReadAsync(Ct))
        {
            ids.Add(reader.IsDBNull(0) ? null : reader.GetString(0));
        }

        return ids;
    }

    private ApiTestHost CreateApi(ScriptedChatModel model) => new(
        postgres.ConnectionString,
        model,
        new Dictionary<string, string?>
        {
            ["Customer:Folder"] = _customer.Folder,
            ["Connectors:gudang:Token"] = "a-gudang-key-for-tests-only",
            ["Connectors:gudang:Url"] = _system.Url,
        },
        configureServices: services =>
        {
            // It would fetch the day's rows before the question does.
            services.Remove(services.Single(service => service.ImplementationType == typeof(ConnectorStartup)));
            services.AddSingleton<ILoggerProvider>(_log);
        });

    /// <summary>The application's own lines with the trace id of the scope they were written in, as the console shows them.</summary>
    private sealed class LinesWithTheirId : ILoggerProvider, ISupportExternalScope
    {
        private readonly Lock _gate = new();
        private readonly List<(string? TraceId, string Message)> _lines = [];
        private IExternalScopeProvider _scopes = null!;

        public IReadOnlyList<(string? TraceId, string Message)> Lines
        {
            get
            {
                lock (_gate)
                {
                    return [.. _lines];
                }
            }
        }

        public void Clear()
        {
            lock (_gate)
            {
                _lines.Clear();
            }
        }

        public ILogger CreateLogger(string categoryName) => new Logger(this, categoryName.StartsWith("PrivateAI.", StringComparison.Ordinal));

        public void SetScopeProvider(IExternalScopeProvider scopeProvider) => _scopes = scopeProvider;

        public void Dispose()
        {
        }

        private void Add(string message)
        {
            string? id = null;
            _scopes.ForEachScope<object?>((scope, _) =>
            {
                if (scope is IEnumerable<KeyValuePair<string, object>> values)
                {
                    id = values.FirstOrDefault(value => value.Key == "TraceId").Value as string ?? id;
                }
            }, null);
            lock (_gate)
            {
                _lines.Add((id, message));
            }
        }

        private sealed class Logger(LinesWithTheirId owner, bool isOurs) : ILogger
        {
            public IDisposable? BeginScope<TState>(TState state)
                where TState : notnull => null;

            public bool IsEnabled(LogLevel logLevel) => isOurs;

            public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
            {
                if (isOurs)
                {
                    owner.Add(formatter(state, exception));
                }
            }
        }
    }

    /// <summary>The customer's system: a web server on this computer that keeps the id each request came with.</summary>
    private sealed class Warehouse(WebApplication app, List<string> traceParents) : IAsyncDisposable
    {
        public string Url { get; } = $"{app.Services.GetRequiredService<IServer>().Features.Get<IServerAddressesFeature>()!.Addresses.Single()}/";

        public IReadOnlyList<string> TraceParents
        {
            get
            {
                lock (traceParents)
                {
                    return [.. traceParents];
                }
            }
        }

        public static async Task<Warehouse> StartAsync(CancellationToken cancellationToken)
        {
            var builder = WebApplication.CreateSlimBuilder();
            builder.WebHost.UseUrls("http://127.0.0.1:0");
            builder.Logging.ClearProviders();
            var app = builder.Build();
            var traceParents = new List<string>();
            app.MapGet("/api/barang", (HttpRequest request) =>
            {
                lock (traceParents)
                {
                    traceParents.Add(request.Headers.TraceParent.ToString());
                }

                return Results.Content(
                    """[{ "kode": "B-01", "nama": "Kardus", "rak": "A" }, { "kode": "B-02", "nama": "Lakban", "rak": "B" }]""", "application/json");
            });
            await app.StartAsync(cancellationToken);
            return new Warehouse(app, traceParents);
        }

        public ValueTask DisposeAsync() => app.DisposeAsync();
    }
}
