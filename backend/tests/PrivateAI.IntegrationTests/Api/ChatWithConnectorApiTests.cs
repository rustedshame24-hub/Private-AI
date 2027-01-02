using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using PrivateAI.Chat.Application;
using PrivateAI.Chat.Domain;
using PrivateAI.IntegrationTests.Persistence;
using PrivateAI.SharedKernel.Chat;
using PrivateAI.SharedKernel.Tools;
using PrivateAI.Sources.Connectors;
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
        "gudang", "Gudang", "Stock of goods in the warehouse, goods in and out.", ["stok kardus tinggal berapa?"])
    {
        Words = new ConnectorQuestionWords(["stok"]),
    };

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

    /// <summary>The whole way: the choices are streamed and kept, and a letter is answered as its question.</summary>
    [Fact]
    public async Task An_unclear_message_gets_choices_and_a_letter_is_answered()
    {
        postgres.SkipIfUnavailable();
        var model = ScriptedChatModel.Rounds(
            [new ChatTextDelta("Kardus di rak 1 tinggal 40."), new ChatCompleted(Stats)],
            [new ChatTextDelta("stok kardus di rak 1 mana yang menipis?"), new ChatCompleted(Stats)],
            [new ChatTextDelta("Lakban menipis."), new ChatCompleted(Stats)]);
        await using var api = CreateApi(model);
        using var client = api.CreateClient();
        var first = await AskAsync(client, "stok kardus di rak 1?", conversationId: null);
        var conversationId = first[0].Data.GetProperty("conversationId").GetGuid();

        var asked = await AskAsync(client, "mana yang menipis?", conversationId);
        var answered = await AskAsync(client, "b", conversationId);

        Assert.Equal(["conversation", "source", "delta", "done"], asked.Select(sse => sse.Name));
        Assert.Equal(
            [("A", "Stok kardus di rak 1 mana yang menipis?"), ("B", "Mana yang menipis, dari semua stok?")], ChoicesOf(asked[^1].Data));
        Assert.Equal(asked[2].Data.GetProperty("text").GetString(), asked[^1].Data.GetProperty("content").GetString());
        Assert.Equal(JsonValueKind.Null, answered[^1].Data.GetProperty("choices").ValueKind);
        Assert.Equal("Mana yang menipis, dari semua stok?", model.LastRequest!.Messages[^1].Content);

        var conversation = await client.GetFromJsonAsync<JsonElement>($"/api/conversations/{conversationId}", Ct);
        var messages = conversation.GetProperty("messages").EnumerateArray().ToList();
        Assert.Equal(["stok kardus di rak 1?", "mana yang menipis?", "b"], messages.Where((_, index) => index % 2 == 0).Select(ContentOf));
        Assert.Equal([0, 0, 0, 2, 0, 0], messages.Select(message => ChoicesOf(message).Count));
    }

    [Fact]
    public async Task A_built_in_source_has_a_label_too()
    {
        postgres.SkipIfUnavailable();
        var model = ScriptedChatModel.Replying(Stats, "Halo!");
        await using var api = CreateApi(model);
        using var client = api.CreateClient();

        using var response = await client.PostAsJsonAsync("/api/chat", new { message = "halo", source = "chat" }, Ct);

        var events = Sse.Parse(await response.Content.ReadAsStringAsync(Ct));
        Assert.Equal(("chat", "request", "Biasa"), SourceOf(events[1].Data));
        Assert.Equal(("chat", "Biasa"), AnswerSourceOf(events[^1].Data));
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

    private static async Task<IReadOnlyList<SseEvent>> AskAsync(HttpClient client, string message, Guid? conversationId)
    {
        using var response = await client.PostAsJsonAsync("/api/chat", new { conversationId, message, source = "gudang" }, Ct);
        return Sse.Parse(await response.Content.ReadAsStringAsync(Ct));
    }

    private static string? ContentOf(JsonElement message) => message.GetProperty("content").GetString();

    private static IReadOnlyList<(string? Letter, string? Question)> ChoicesOf(JsonElement message) =>
        message.GetProperty("choices") is { ValueKind: JsonValueKind.Array } choices
            ? [.. choices.EnumerateArray().Select(choice => (choice.GetProperty("letter").GetString(), choice.GetProperty("question").GetString()))]
            : [];

    private static (string? Source, string? ChosenBy, string? Label) SourceOf(JsonElement sourceEvent) =>
        (sourceEvent.GetProperty("source").GetString(), sourceEvent.GetProperty("chosenBy").GetString(), sourceEvent.GetProperty("label").GetString());

    private static (string? Source, string? Label) AnswerSourceOf(JsonElement message) =>
        (message.GetProperty("answerSource").GetString(), message.GetProperty("answerSourceLabel").GetString());

    private ApiTestHost CreateApi(ScriptedChatModel model) =>
        new(postgres.ConnectionString, model, configureServices: services =>
        {
            services.AddSingleton<IAnswerSource>(new ConnectorAnswerSource(Warehouse, (_, _) => Task.FromResult<IChatToolbox?>(new OneTool())));
        });

    private sealed class OneTool : IChatToolbox
    {
        public IReadOnlyList<ChatTool> Tools { get; } = [new(ToolName, "Checks stock.", [new("barang", "What to look up.", Required: false)])];

        public IReadOnlyList<CatalogTool> Catalog => [new(Tools[0], ToolEffect.ReadsData, Version: "0123456789abcdef")];

        public int ReservedTokens => 50;

        public string Instructions(DateOnly today) => $"Use {ToolName}.";

        public string AnswerInstructions(DateOnly today, IReadOnlyList<ChatToolResult> results) =>
            $"Answer from: {string.Join(" | ", results.Select(result => result.Content))}";

        public ChatToolCall? HelpCall(string message) => null;

        public FollowUpGuide FollowUp { get; } = new("stock in the warehouse", "stock");

        public IReadOnlyList<RewriteProblem> RewriteProblems(FollowUpRewrite rewrite) => [];

        public Task<ChatToolResult> RunAsync(ChatToolCall toolCall, AskedQuestion question, CancellationToken cancellationToken) =>
            Task.FromResult(new ChatToolResult("kardus: 40", Succeeded: true, RecordCount: 1));

        public Task<ChatToolResult> RunAgainAsync(ChatToolCall toolCall, DateOnly askedOn, CancellationToken cancellationToken) =>
            throw new NotSupportedException();
    }
}
