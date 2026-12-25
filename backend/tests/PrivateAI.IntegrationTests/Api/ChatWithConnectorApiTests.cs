using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using PrivateAI.Application.Chat;
using PrivateAI.Application.Connectors;
using PrivateAI.Domain.Conversations;
using PrivateAI.IntegrationTests.Persistence;
using PrivateAI.SharedKernel.Tools;
using PrivateAI.TestSupport;

namespace PrivateAI.IntegrationTests.Api;

/// <summary>
/// POST /api/chat answered from a system registered by a connector file: the real API and PostgreSQL; the chat model
/// is scripted and a made-up system ("gudang") stands in for the connector.
/// </summary>
[Collection(PostgresCollectionDefinition.Name)]
public sealed class ChatWithConnectorApiTests(PostgresFixture postgres)
{
    private const string ToolName = "cek_stok";

    private static readonly GenerationStats Stats =
        new(promptTokens: 400, completionTokens: 10, duration: TimeSpan.FromSeconds(1));

    private static readonly ConnectorSource Warehouse = new(
        "gudang", "Gudang", "Stock of goods in the warehouse, goods in and out.", ["stok kardus tinggal berapa?"]);

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task A_question_for_a_connector_streams_its_label_and_tool_call_and_keeps_them()
    {
        postgres.SkipIfUnavailable();
        var model = ScriptedChatModel.Rounds(
            [new ChatToolCallRequested(new ChatToolCall(ToolName, new Dictionary<string, string> { ["barang"] = "kardus" })), new ChatCompleted(Stats)],
            [new ChatTextDelta("Kardus tinggal 40."), new ChatCompleted(Stats)]);
        await using var api = CreateApi(model);
        using var client = api.CreateClient();

        using var response = await client.PostAsJsonAsync("/api/chat", new { message = "stok kardus?", source = "gudang" }, Ct);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var events = Sse.Parse(await response.Content.ReadAsStringAsync(Ct));
        Assert.Equal(["conversation", "source", "toolCall", "delta", "done"], events.Select(sse => sse.Name));
        Assert.Equal(("gudang", "request", "Gudang"), SourceOf(events[1].Data));
        Assert.Equal(ToolName, events[2].Data.GetProperty("name").GetString());
        Assert.Equal(("gudang", "Gudang"), AnswerSourceOf(events[4].Data));

        var conversationId = events[0].Data.GetProperty("conversationId").GetGuid();
        var conversation = await client.GetFromJsonAsync<JsonElement>($"/api/conversations/{conversationId}", Ct);
        var messages = conversation.GetProperty("messages").EnumerateArray().ToList();
        Assert.Equal((null, null), AnswerSourceOf(messages[0]));
        Assert.Equal(("gudang", "Gudang"), AnswerSourceOf(messages[1]));
    }

    [Fact]
    public async Task A_built_in_source_has_no_label_the_ui_knows_its_own()
    {
        postgres.SkipIfUnavailable();
        var model = ScriptedChatModel.Replying(Stats, "Halo!");
        await using var api = CreateApi(model);
        using var client = api.CreateClient();

        using var response = await client.PostAsJsonAsync("/api/chat", new { message = "halo", source = "chat" }, Ct);

        var events = Sse.Parse(await response.Content.ReadAsStringAsync(Ct));
        Assert.Equal(("chat", "request", null), SourceOf(events[1].Data));
        Assert.Equal(("chat", null), AnswerSourceOf(events[^1].Data));
    }

    [Fact]
    public async Task An_unknown_source_is_a_400_that_names_the_connectors()
    {
        postgres.SkipIfUnavailable();
        var model = ScriptedChatModel.Replying(Stats, "Tidak terpakai.");
        await using var api = CreateApi(model);
        using var client = api.CreateClient();

        using var response = await client.PostAsJsonAsync("/api/chat", new { message = "stok kardus?", source = "tidak-ada" }, Ct);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        var problem = await response.Content.ReadFromJsonAsync<JsonElement>(Ct);
        var error = Assert.Single(problem.GetProperty("errors").GetProperty("source").EnumerateArray()).GetString();
        Assert.Contains("gudang", error, StringComparison.Ordinal);
        Assert.Null(model.LastRequest);
    }

    private static (string? Source, string? ChosenBy, string? Label) SourceOf(JsonElement sourceEvent) =>
        (sourceEvent.GetProperty("source").GetString(), sourceEvent.GetProperty("chosenBy").GetString(), sourceEvent.GetProperty("label").GetString());

    private static (string? Source, string? Label) AnswerSourceOf(JsonElement message) =>
        (message.GetProperty("answerSource").GetString(), message.GetProperty("answerSourceLabel").GetString());

    private ApiTestHost CreateApi(ScriptedChatModel model) =>
        new(postgres.ConnectionString, model, configureServices: services =>
        {
            services.RemoveAll<IConnectorRegistry>();
            services.AddSingleton<IConnectorRegistry>(new OneConnector(Warehouse, new OneTool()));
        });

    private sealed class OneConnector(ConnectorSource source, IChatToolbox toolbox) : IConnectorRegistry
    {
        public IReadOnlyList<ConnectorSource> Sources { get; } = [source];

        public Task<IChatToolbox?> ToolboxAsync(string connectorId, CancellationToken cancellationToken) =>
            Task.FromResult<IChatToolbox?>(connectorId == source.Id ? toolbox : null);
    }

    private sealed class OneTool : IChatToolbox
    {
        public IReadOnlyList<ChatTool> Tools { get; } = [new(ToolName, "Checks stock.", [new("barang", "What to look up.", Required: false)])];

        public int ReservedTokens => 50;

        public string Instructions(DateOnly today) => $"Use {ToolName}.";

        public string AnswerInstructions(DateOnly today, IReadOnlyList<ChatToolResult> results) =>
            $"Answer from: {string.Join(" | ", results.Select(result => result.Content))}";

        public Task<ChatToolResult> RunAsync(ChatToolCall toolCall, CancellationToken cancellationToken) =>
            Task.FromResult(new ChatToolResult("kardus: 40", Succeeded: true, RecordCount: 1));
    }
}
