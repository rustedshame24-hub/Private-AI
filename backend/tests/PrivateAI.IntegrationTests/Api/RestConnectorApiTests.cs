using System.Net;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Diagnostics.HealthChecks;
using PrivateAI.API.Checking;
using PrivateAI.Chat.Application;
using PrivateAI.Chat.Domain;
using PrivateAI.Infrastructure.Connectors;
using PrivateAI.Infrastructure.Customers;
using PrivateAI.IntegrationTests.Persistence;
using PrivateAI.SharedKernel.Tools;
using PrivateAI.TestSupport;

namespace PrivateAI.IntegrationTests.Api;

/// <summary>
/// A system that only has a REST API ("gudang", made up), registered with nothing but a connector file, its prompt files
/// and a key. The real API, HTTP client and PostgreSQL; only what the system sends back and the chat model are scripted.
/// </summary>
[Collection(PostgresCollectionDefinition.Name)]
public sealed class RestConnectorApiTests(PostgresFixture postgres) : IDisposable
{
    private const string TestKey = "a-gudang-key-for-tests-only";
    private const string KeyHeader = "X-Api-Key";
    private const string Question = "barang di rak A?";

    private static readonly GenerationStats Stats = new(promptTokens: 400, completionTokens: 10, duration: TimeSpan.FromSeconds(1));

    private readonly TestCustomer _customer = new TestCustomer()
        .WithConnector("gudang.json", ConnectorFile)
        .WithPrompt("gudang-instructions.md", "Today is {today}. Look up goods with daftar_barang.")
        .WithPrompt("gudang-help.md", "Goods can be asked by shelf.");

    private readonly Warehouse _system = new();

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public void Dispose()
    {
        _customer.Dispose();
        _system.Dispose();
    }

    [Fact]
    public async Task A_question_is_answered_from_the_systems_rows_end_to_end()
    {
        postgres.SkipIfUnavailable();
        var model = ScriptedChatModel.Rounds(Asks("A"), Says("Hanya kardus."));
        await using var api = CreateApi(postgres.ConnectionString, model);
        using var client = api.CreateClient();

        using var response = await client.PostAsJsonAsync("/api/chat", new { message = Question, source = "gudang" }, Ct);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var events = Sse.Parse(await response.Content.ReadAsStringAsync(Ct));
        var toolCall = Assert.Single(events, sse => sse.Name == "toolCall").Data;
        Assert.True(toolCall.GetProperty("succeeded").GetBoolean());
        Assert.Equal(["daftar_barang", "jumlah_barang", "bantuan_barang"], model.Requests[0].Tools!.Select(tool => tool.Name));

        var told = model.Requests[1].Messages[0].Content;
        Assert.Contains("<goods_data>\nThe warehouse system lists 1 item matching rak A:\n- Kardus (B-01), rak A\n</goods_data>", told.ReplaceLineEndings("\n"), StringComparison.Ordinal);
        Assert.Contains("- Other questions are asked in a separate message.", told, StringComparison.Ordinal); // plain chat is always there
        Assert.DoesNotContain("- Nothing else can be asked.", told, StringComparison.Ordinal);
        Assert.Equal([TestKey], _system.Keys.Distinct());
    }

    [Fact]
    public async Task It_is_listed_with_its_tools_and_the_name_of_the_system_and_never_its_key()
    {
        postgres.SkipIfUnavailable();
        await using var api = CreateApi(postgres.ConnectionString, ScriptedChatModel.Replying(Stats, "-"));
        using var client = api.CreateClient();

        var connectors = await client.GetStringAsync("/api/connectors", Ct);
        var sources = await client.GetFromJsonAsync<JsonElement>("/api/sources", Ct);

        Assert.DoesNotContain(TestKey, connectors, StringComparison.Ordinal);
        var connector = Assert.Single(JsonSerializer.Deserialize<JsonElement>(connectors).EnumerateArray());
        Assert.Equal(("gudang", "rest", true), (connector.GetProperty("id").GetString(), connector.GetProperty("type").GetString(), connector.GetProperty("connected").GetBoolean()));
        Assert.All(connector.GetProperty("tools").EnumerateArray(), tool => Assert.True(tool.GetProperty("active").GetBoolean()));
        Assert.Equal(
            """{"id":"gudang","label":"Gudang","about":"Barang di gudang.","system":"sistem gudang"}""",
            Assert.Single(sources.EnumerateArray(), source => source.GetProperty("id").GetString() == "gudang").GetRawText());
        Assert.Equal(HealthStatus.Healthy, await HealthAsync(api));
    }

    [Fact]
    public async Task While_the_system_is_down_the_chat_says_so_and_the_health_is_degraded()
    {
        postgres.SkipIfUnavailable();
        _system.Status = HttpStatusCode.ServiceUnavailable;
        var model = ScriptedChatModel.Rounds(Asks("A"), Says("Data gudang sedang tidak tersedia."));
        await using var api = CreateApi(postgres.ConnectionString, model);
        using var client = api.CreateClient();

        using var response = await client.PostAsJsonAsync("/api/chat", new { message = Question, source = "gudang" }, Ct);

        var events = Sse.Parse(await response.Content.ReadAsStringAsync(Ct));
        Assert.Equal("done", events[^1].Name);
        Assert.False(Assert.Single(events, sse => sse.Name == "toolCall").Data.GetProperty("succeeded").GetBoolean());
        Assert.Contains("The warehouse system could not be asked.", model.Requests[1].Messages[0].Content, StringComparison.Ordinal);
        Assert.Equal(HealthStatus.Degraded, await HealthAsync(api));
    }

    [Fact]
    public async Task The_check_command_reaches_it_and_asks_its_test_questions()
    {
        postgres.SkipIfUnavailable();
        var model = ScriptedChatModel.Rounds(Says("""{"sumber": "gudang"}"""), Asks("A"), Says("Hanya kardus."));

        var (exitCode, report) = await CheckAsync(model);

        Assert.Equal(
            $"""
            Customer Demo, configuration version {TestCustomer.Version}
              ok       customer folder

            Connector gudang (Gudang) at http://gudang.test/
              ok       connected
              ok       tool daftar_barang
              ok       tool jumlah_barang
              ok       tool bantuan_barang

            Test questions for gudang, asked to {ApiTestHost.DefaultModel}
              ok       "{Question}" -> daftar_barang (rak: A), 1 record(s)

            No problems found.

            """.ReplaceLineEndings("\n"),
            report);
        Assert.Equal(0, exitCode);
    }

    [Fact]
    public async Task The_check_command_says_which_setting_has_a_key_the_system_refuses()
    {
        postgres.SkipIfUnavailable();
        _system.Status = HttpStatusCode.Unauthorized;

        var (exitCode, report) = await CheckAsync(ScriptedChatModel.Replying(Stats, "-"));

        Assert.Contains("  PROBLEM  not connected: api/barang refused the key. Is 'Connectors:gudang:Token' the key of this system?\n", report, StringComparison.Ordinal);
        Assert.Equal(1, exitCode);
    }

    private static IReadOnlyList<ChatStreamUpdate> Says(string text) => [new ChatTextDelta(text), new ChatCompleted(Stats)];

    private static IReadOnlyList<ChatStreamUpdate> Asks(string shelf) =>
        [new ChatToolCallRequested(new ChatToolCall("daftar_barang", new Dictionary<string, string> { ["rak"] = shelf })), new ChatCompleted(Stats)];

    private static async Task<HealthStatus> HealthAsync(ApiTestHost api)
    {
        var report = await api.Services.GetRequiredService<HealthCheckService>().CheckHealthAsync(registration => registration.Name == "connectors", Ct);
        return report.Entries["connectors"].Status;
    }

    private async Task<(int ExitCode, string Report)> CheckAsync(ScriptedChatModel model)
    {
        // A database of its own: documents that other tests left behind would be offered to the picker.
        await using var api = CreateApi((await postgres.CreateIsolatedDatabaseAsync(Ct))!, model);
        var customer = CustomerFolder.Load(api.Services.GetRequiredService<IConfiguration>(), _customer.Folder);
        await using var output = new StringWriter();

        var exitCode = await CheckCommand.From(["check", "gudang"], output)!.RunAsync(api.Services, customer, Ct);

        var report = output.ToString().ReplaceLineEndings("\n");
        Assert.DoesNotContain(TestKey, report, StringComparison.Ordinal);
        return (exitCode, report);
    }

    private ApiTestHost CreateApi(string database, ScriptedChatModel model) => new(
        database,
        model,
        new Dictionary<string, string?> { ["Customer:Folder"] = _customer.Folder, ["Connectors:gudang:Token"] = TestKey },
        configureServices: services => services.AddHttpClient(RestRowFeed.HttpClientName).ConfigurePrimaryHttpMessageHandler(() => _system));

    /// <summary>What the system answers, whatever it is asked, and the keys it was asked with.</summary>
    private sealed class Warehouse : HttpMessageHandler
    {
        private readonly Lock _gate = new();
        private readonly List<string> _keys = [];

        public HttpStatusCode Status { get; set; } = HttpStatusCode.OK;

        public IReadOnlyList<string> Keys
        {
            get
            {
                lock (_gate)
                {
                    return [.. _keys];
                }
            }
        }

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            lock (_gate)
            {
                _keys.AddRange(request.Headers.TryGetValues(KeyHeader, out var keys) ? keys : ["none"]);
            }

            return Task.FromResult(new HttpResponseMessage(Status)
            {
                Content = new StringContent(
                    """[{ "kode": "B-01", "nama": "Kardus", "rak": "A" }, { "kode": "B-02", "nama": "Lakban", "rak": "B" }]""", Encoding.UTF8, "application/json"),
            });
        }
    }

    internal const string ConnectorFile = $$"""
        {
          "id": "gudang",
          "type": "rest",
          "url": "http://gudang.test/",
          "auth": { "type": "apiKey", "header": "{{KeyHeader}}" },
          "source": { "label": "Gudang", "system": "sistem gudang", "about": "Barang di gudang.", "description": "Goods in the warehouse.", "dataWords": ["barang"] },
          "data": { "barang": { "path": "api/barang", "columns": { "kode": "text", "nama": "text", "rak": "text" }, "required": ["kode", "nama"] } },
          "catalog": {
            "data": "barang", "noun": "barang", "item": "item", "items": "items", "system": "the warehouse system",
            "name": "{nama}", "identify": "{nama}, kode {kode}", "order": ["kode"], "missing": "tidak tercatat",
            "line": [{ "text": "{nama} ({kode}), rak {rak}" }],
            "limits": { "rows": 20, "chartCategories": 40, "tokensPerRow": 40 },
            "fields": {
              "barang": { "kind": "text", "label": "barang", "column": "nama", "codeColumn": "kode", "description": "Item number or name." },
              "rak": { "kind": "category", "label": "rak", "column": "rak", "description": "Shelf." }
            }
          },
          "tools": {
            "list": { "name": "daftar_barang", "description": "List the goods." },
            "count": { "name": "jumlah_barang", "description": "Count the goods.", "arguments": { "per": "What to count by: rak." } },
            "help": { "name": "bantuan_barang", "description": "List what can be asked.", "text": "prompts/gudang-help.md" }
          },
          "texts": {
            "instructions": "prompts/gudang-instructions.md",
            "answer": {
              "asked": "The warehouse system was asked for its goods", "tag": "goods_data",
              "rules": [
                { "text": "Other questions are asked in a separate message.", "onlyWith": ["chat"] },
                { "text": "Nothing else can be asked.", "onlyWithout": ["chat"] }
              ]
            },
            "followUp": { "about": "the goods in the warehouse", "topic": "goods" }
          },
          "testQuestions": [{ "question": "{{Question}}", "tool": "daftar_barang", "arguments": { "rak": "A" } }]
        }
        """;
}
