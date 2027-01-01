using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Diagnostics.HealthChecks;
using PrivateAI.Chat.Application;
using PrivateAI.Chat.Domain;
using PrivateAI.IntegrationTests.Persistence;
using PrivateAI.SharedKernel.Tools;
using PrivateAI.Sources.Connectors;
using PrivateAI.Sources.Connectors.Rest;
using PrivateAI.TestSupport;

namespace PrivateAI.IntegrationTests.Api;

/// <summary>
/// A system registered the way an administrator does it: a connector file in a folder and a token in the
/// configuration. The real API, connector registry and PostgreSQL; only the remote system ("gudang", made up) and the
/// chat model are scripted.
/// </summary>
[Collection(PostgresCollectionDefinition.Name)]
public sealed class ConnectorApiTests(PostgresFixture postgres) : IDisposable
{
    private const string TestToken = "a-gudang-token-for-tests-only";
    private const string HealthCheckName = "connectors";

    private static readonly GenerationStats Stats =
        new(promptTokens: 400, completionTokens: 10, duration: TimeSpan.FromSeconds(1));

    private static readonly RemoteTool StockTool = ScriptedToolServer.Tool(
        "cek_stok",
        "Stock of one item in the warehouse.",
        """{ "barang": { "type": "string", "description": "The item." }, "minimal": { "type": "integer", "description": "Only below this." } }""",
        "barang");

    private static readonly RemoteTool GoodsInTool = ScriptedToolServer.Tool(
        "barang_masuk", "Goods received in a period.", """{ "dari": { "type": "string", "description": "From, yyyy-MM-dd." } }""");

    private static readonly RemoteTool DeleteTool = ScriptedToolServer.Tool(
        "hapus_stok", "Deletes an item.", """{ "barang": { "type": "string", "description": "The item." } }""", "barang");

    private static readonly RemoteTool SummaryTool = ScriptedToolServer.Tool(
        "ringkasan_stok", "Counts items per rack.", """{ "per": { "type": "string", "description": "One of: rack." } }""", "per");

    private static readonly RemoteToolResult StockResult = new("""{"rows":[{"barang":"kardus","stok":40}]}""",
        JsonSerializer.Deserialize<JsonElement>("""{"rows":[{"barang":"kardus","stok":40}]}"""), IsError: false);

    private readonly TestCustomer _customer = new();

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public void Dispose() => _customer.Dispose();

    [Fact]
    public async Task Connectors_are_listed_with_their_tools_and_fingerprints_and_never_a_token()
    {
        postgres.SkipIfUnavailable();
        await using var api = CreateApi(new ScriptedToolServer([StockTool, GoodsInTool, DeleteTool], StockResult), ScriptedChatModel.Replying(Stats, "-"));
        using var client = api.CreateClient();

        using var response = await client.GetAsync("/api/connectors", Ct);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var body = await response.Content.ReadAsStringAsync(Ct);
        Assert.DoesNotContain("token", body, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain(TestToken, body, StringComparison.Ordinal);

        var connector = Assert.Single(JsonSerializer.Deserialize<JsonElement>(body).EnumerateArray());
        Assert.Equal("gudang", connector.GetProperty("id").GetString());
        Assert.Equal("Gudang", connector.GetProperty("label").GetString());
        Assert.True(connector.GetProperty("connected").GetBoolean());

        var tools = connector.GetProperty("tools").EnumerateArray().ToDictionary(tool => tool.GetProperty("name").GetString()!);
        Assert.Equal(["barang_masuk", "cek_stok", "hapus_stok", "ringkasan_stok"], tools.Keys.Order(StringComparer.Ordinal));
        Assert.True(tools["cek_stok"].GetProperty("active").GetBoolean());
        Assert.Equal(ToolDefinitionHash.Compute(StockTool), tools["cek_stok"].GetProperty("sha256").GetString());
        Assert.Equal("barang", tools["cek_stok"].GetProperty("parameters")[0].GetProperty("name").GetString());

        Assert.False(tools["barang_masuk"].GetProperty("active").GetBoolean());
        Assert.StartsWith("Not pinned yet", tools["barang_masuk"].GetProperty("reason").GetString(), StringComparison.Ordinal);
        Assert.Equal(ToolDefinitionHash.Compute(GoodsInTool), tools["barang_masuk"].GetProperty("sha256").GetString());
        Assert.StartsWith("Not in the connector file", tools["hapus_stok"].GetProperty("reason").GetString(), StringComparison.Ordinal);
        Assert.Equal("The system does not offer this tool.", tools["ringkasan_stok"].GetProperty("reason").GetString());
    }

    [Fact]
    public async Task A_question_for_a_connector_is_answered_from_the_remote_tool_end_to_end()
    {
        postgres.SkipIfUnavailable();
        var server = new ScriptedToolServer([StockTool, GoodsInTool], StockResult);
        var model = ScriptedChatModel.Rounds(
            [new ChatToolCallRequested(new ChatToolCall("cek_stok", new Dictionary<string, string> { ["barang"] = "kardus", ["minimal"] = "100" })), new ChatCompleted(Stats)],
            [new ChatTextDelta("Kardus tinggal 40."), new ChatCompleted(Stats)]);
        await using var api = CreateApi(server, model);
        using var client = api.CreateClient();

        using var response = await client.PostAsJsonAsync("/api/chat", new { message = "stok kardus?", source = "gudang" }, Ct);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var events = Sse.Parse(await response.Content.ReadAsStringAsync(Ct));
        var toolCall = Assert.Single(events, sse => sse.Name == "toolCall").Data;
        Assert.True(toolCall.GetProperty("succeeded").GetBoolean());

        var (name, arguments) = Assert.Single(server.Calls);
        Assert.Equal("cek_stok", name);
        Assert.Equal("kardus", arguments["barang"]);
        Assert.Equal(100L, arguments["minimal"]);

        // Only the pinned tool is offered; the one not pinned yet is not.
        Assert.Equal(["cek_stok"], model.Requests[0].Tools!.Select(tool => tool.Name));
        var answerPrompt = model.Requests[1].Messages[0].Content;
        Assert.Contains("<external_data>", answerPrompt, StringComparison.Ordinal);
        Assert.Contains("\"stok\":40", answerPrompt, StringComparison.Ordinal);

        var conversationId = events[0].Data.GetProperty("conversationId").GetGuid();
        var conversation = await client.GetFromJsonAsync<JsonElement>($"/api/conversations/{conversationId}", Ct);
        Assert.Equal("gudang", conversation.GetProperty("messages")[1].GetProperty("answerSource").GetString());
    }

    [Fact]
    public async Task A_chart_from_a_connector_reaches_the_reply_and_is_kept()
    {
        postgres.SkipIfUnavailable();
        var rows = """{"rows":[{"group":"R1","count":40},{"group":"R2","count":12}]}""";
        var server = new ScriptedToolServer([StockTool, SummaryTool], new RemoteToolResult(rows, JsonSerializer.Deserialize<JsonElement>(rows), IsError: false));
        var model = ScriptedChatModel.Rounds(
            [new ChatToolCallRequested(new ChatToolCall("ringkasan_stok", new Dictionary<string, string> { ["per"] = "rack", ["chart"] = "bar" })), new ChatCompleted(Stats)],
            [new ChatTextDelta("Rak R1 paling banyak."), new ChatCompleted(Stats)]);
        await using var api = CreateApi(server, model);
        using var client = api.CreateClient();

        using var response = await client.PostAsJsonAsync("/api/chat", new { message = "grafik stok per rak", source = "gudang" }, Ct);

        var events = Sse.Parse(await response.Content.ReadAsStringAsync(Ct));
        var chart = Assert.Single(events, sse => sse.Name == "toolCall").Data.GetProperty("chart");
        Assert.Equal("bar", chart.GetProperty("kind").GetString());
        Assert.Equal("Stok per rak", chart.GetProperty("title").GetString());
        Assert.Equal(["R1", "R2"], chart.GetProperty("categories").EnumerateArray().Select(category => category.GetString()));
        Assert.Equal(new Dictionary<string, object?> { ["per"] = "rack" }, Assert.Single(server.Calls).Arguments);
        Assert.Contains("A chart of this data is shown", model.Requests[1].Messages[0].Content, StringComparison.Ordinal);

        var conversationId = events[0].Data.GetProperty("conversationId").GetGuid();
        var conversation = await client.GetFromJsonAsync<JsonElement>($"/api/conversations/{conversationId}", Ct);
        var kept = conversation.GetProperty("messages")[1].GetProperty("toolCalls")[0].GetProperty("chart");
        Assert.Equal([40, 12], kept.GetProperty("series")[0].GetProperty("values").EnumerateArray().Select(value => value.GetInt32()));
    }

    [Fact]
    public async Task When_the_remote_system_is_down_the_chat_still_answers()
    {
        postgres.SkipIfUnavailable();
        var server = new ScriptedToolServer([StockTool], StockResult) { Failure = RemoteToolServerError.Unreachable };
        var model = ScriptedChatModel.Replying(Stats, "Sistem gudang sedang tidak bisa dihubungi.");
        await using var api = CreateApi(server, model);
        using var client = api.CreateClient();

        using var response = await client.PostAsJsonAsync("/api/chat", new { message = "stok kardus?", source = "gudang" }, Ct);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Contains("done", Sse.Parse(await response.Content.ReadAsStringAsync(Ct)).Select(sse => sse.Name));
        var request = Assert.Single(model.Requests);
        Assert.Contains("cannot be reached", request.Messages[0].Content, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Health_is_degraded_while_a_connector_is_not_connected()
    {
        postgres.SkipIfUnavailable();
        var server = new ScriptedToolServer([StockTool], StockResult) { Failure = RemoteToolServerError.Unreachable };
        await using var api = CreateApi(server, ScriptedChatModel.Replying(Stats, "-"));

        var report = await ConnectorHealthAsync(api);

        Assert.Equal(HealthStatus.Degraded, report.Status);
        Assert.Contains("gudang", report.Description, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Health_is_healthy_once_every_connector_is_connected()
    {
        postgres.SkipIfUnavailable();
        await using var api = CreateApi(new ScriptedToolServer([StockTool], StockResult), ScriptedChatModel.Replying(Stats, "-"));
        using var client = api.CreateClient();
        await client.GetAsync("/api/connectors", Ct);

        var report = await ConnectorHealthAsync(api);

        Assert.Equal(HealthStatus.Healthy, report.Status);
    }

    [Fact]
    public async Task Without_connector_files_nothing_changes()
    {
        postgres.SkipIfUnavailable();
        await using var api = new ApiTestHost(postgres.ConnectionString, ScriptedChatModel.Replying(Stats, "-"));
        using var client = api.CreateClient();

        var connectors = await client.GetFromJsonAsync<JsonElement>("/api/connectors", Ct);

        Assert.Equal(0, connectors.GetArrayLength());
        Assert.Equal(HealthStatus.Healthy, (await ConnectorHealthAsync(api)).Status);
    }

    /// <summary>
    /// What the UI needs to show a source; a connector is one more, without a change to the UI. Those of the HR
    /// system come before it: their files say where they go.
    /// </summary>
    [Fact]
    public async Task The_sources_are_listed_for_the_ui_in_the_order_they_ask_for()
    {
        postgres.SkipIfUnavailable();
        _customer.WithDemoConnector("attendance").WithDemoConnector("employees");
        await using var api = CreateApi(new ScriptedToolServer([StockTool], StockResult), ScriptedChatModel.Replying(Stats, "-"));
        using var client = api.CreateClient();

        var sources = await client.GetFromJsonAsync<JsonElement>("/api/sources", Ct);

        Assert.Equal(
            ["chat", "documents", "attendance", "employees", "gudang", "notes", "conversations"],
            sources.EnumerateArray().Select(source => source.GetProperty("id").GetString()));
        Assert.Equal(
            """{"id":"chat","label":"Biasa","about":"Jawaban dari model saja, tanpa data tambahan.","system":null}""", sources[0].GetRawText());
        Assert.Equal("""{"id":"gudang","label":"Gudang","about":"Stok barang di gudang.","system":"Gudang"}""", sources[4].GetRawText());
    }

    private static async Task<HealthReportEntry> ConnectorHealthAsync(ApiTestHost api)
    {
        var report = await api.Services.GetRequiredService<HealthCheckService>()
            .CheckHealthAsync(registration => registration.Name == HealthCheckName, Ct);
        return report.Entries[HealthCheckName];
    }

    private ApiTestHost CreateApi(ScriptedToolServer server, ScriptedChatModel model)
    {
        _customer.WithConnector("gudang.json", $$"""
            {
              "id": "gudang",
              "type": "mcp",
              "url": "http://gudang.test/mcp",
              "source": { "label": "Gudang", "about": "Stok barang di gudang.", "description": "Stock of goods in the warehouse." },
              "tools": {
                "cek_stok": { "sha256": "{{ToolDefinitionHash.Compute(StockTool)}}" },
                "barang_masuk": {},
                "ringkasan_stok": {
                  "sha256": "{{ToolDefinitionHash.Compute(SummaryTool)}}",
                  "chart": { "label": "group", "value": "count", "title": "Stok per rak" }
                }
              }
            }
            """);
        return new ApiTestHost(
            postgres.ConnectionString,
            model,
            new Dictionary<string, string?>
            {
                ["Customer:Folder"] = _customer.Folder,
                ["Connectors:gudang:Token"] = TestToken,
                ["Connectors:attendance:Token"] = "an-attendance-key-for-tests-only",
                ["Connectors:employees:Token"] = "an-employees-key-for-tests-only",
            },
            configureServices: services => services
                .Replace(ServiceDescriptor.Singleton<IRemoteToolServerFactory>(server))
                .Replace(ServiceDescriptor.Singleton<IRestRowFeed>(new FixedRowFeed())));
    }
}
