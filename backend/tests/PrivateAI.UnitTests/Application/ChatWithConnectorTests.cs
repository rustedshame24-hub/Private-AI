using PrivateAI.Chat.Application;
using PrivateAI.Chat.Application.SendChatMessage;
using PrivateAI.Chat.Application.WriteReply;
using PrivateAI.Chat.Domain;
using PrivateAI.Knowledge.Application;
using PrivateAI.SharedKernel.Chat;
using PrivateAI.SharedKernel.Tools;
using PrivateAI.Sources.Connectors;
using PrivateAI.UnitTests.Application.Attendance;
using PrivateAI.UnitTests.Application.Connectors.Rest;
using PrivateAI.UnitTests.Application.Knowledge;

namespace PrivateAI.UnitTests.Application;

/// <summary>
/// Chat answered from a system registered by a connector file (docs/arsitektur/03-hasil-ukur.md ("Connector MCP"),
/// section 7). The system here is made up ("gudang"): the chat must work for any connector.
/// </summary>
public sealed class ChatWithConnectorTests
{
    private const string DefaultModel = "llama3.1:8b-instruct-q4_K_M";
    private const string SystemPrompt = "Kamu asisten.";
    private const string ToolName = "cek_stok";

    private static readonly SourceId Gudang = new("gudang");
    private static readonly DateTimeOffset T0 = new(2026, 12, 24, 9, 0, 0, TimeSpan.Zero);
    private static readonly GenerationStats PickStats = new(promptTokens: 900, completionTokens: 8, duration: TimeSpan.FromMilliseconds(400));
    private static readonly GenerationStats ReplyStats = new(promptTokens: 300, completionTokens: 20, duration: TimeSpan.FromSeconds(1));

    private static readonly ConnectorSource Warehouse = new(
        "gudang", "Gudang", "Stock of goods in the warehouse, goods in and out.", ["stok kardus tinggal berapa?"]);

    private readonly InMemoryConversationRepository _conversations = new();
    private readonly InMemoryKnowledgeDocumentRepository _documents = new();
    private readonly FixedTimeProvider _clock = new(T0);
    private readonly StubToolbox _tools = new(ToolName, "kardus: 40");

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task A_question_the_picker_gives_to_a_connector_is_answered_with_its_tools()
    {
        var model = ScriptedChatModel.Rounds(Picked("gudang"), CallsTool(), Reply("Kardus tinggal 40."));

        var updates = await CollectAsync(await StartAsync(model, Connector(), "stok kardus tinggal berapa?"));

        Assert.Equal(new ReplySourceChosen(Gudang, AnswerSourceChosenBy.Picker, "Gudang"), updates[0]);
        Assert.Contains("gudang", model.Requests[0].Choice!.Values);
        Assert.Equal([ToolName], model.Requests[1].Tools!.Select(tool => tool.Name));
        Assert.Contains("Use cek_stok to answer.", model.Requests[1].Messages[0].Content, StringComparison.Ordinal);
        Assert.Equal("kardus", Assert.Single(_tools.Calls).Arguments["barang"]);
        Assert.Contains("Answer from: kardus: 40", model.Requests[2].Messages[0].Content, StringComparison.Ordinal);
        var saved = SavedReply();
        Assert.Equal(Gudang, saved.AnswerSource);
        Assert.Equal(ToolName, Assert.Single(saved.ToolCalls!).Name);
    }

    [Fact]
    public async Task A_connector_named_in_the_request_skips_the_picker()
    {
        var model = ScriptedChatModel.Rounds(CallsTool(), Reply("Kardus tinggal 40."));

        var updates = await CollectAsync(await StartAsync(model, Connector(), "stok kardus?", source: "gudang"));

        Assert.Equal(new ReplySourceChosen(Gudang, AnswerSourceChosenBy.Request, "Gudang"), updates[0]);
        Assert.Equal(2, model.Requests.Count);
        Assert.Null(model.Requests[0].Choice);
        Assert.Equal(Gudang, SavedReply().AnswerSource);
    }

    [Fact]
    public async Task An_unknown_source_name_is_refused_and_the_message_names_the_connectors()
    {
        var model = ScriptedChatModel.Replying(ReplyStats, "Tidak terpakai.");

        var outcome = await SendAsync(model, Connector(), "stok kardus?", source: "lain");

        var invalid = outcome.Refused;
        Assert.Equal("source", invalid.Field);
        Assert.Contains("attendance", invalid.Error, StringComparison.Ordinal);
        Assert.Contains("gudang", invalid.Error, StringComparison.Ordinal);
        Assert.Empty(model.Requests);
    }

    [Fact]
    public async Task When_the_connector_cannot_be_used_the_model_is_told_to_say_so()
    {
        var model = ScriptedChatModel.Rounds(Reply("Sistem Gudang sedang tidak bisa dihubungi."));
        var down = new ConnectorAnswerSource(Warehouse, (_, _) => Task.FromResult<IChatToolbox?>(null));

        await CollectAsync(await StartAsync(model, down, "stok kardus?", source: "gudang"));

        var request = Assert.Single(model.Requests);
        Assert.Null(request.Tools);
        Assert.StartsWith(SystemPrompt, request.Messages[0].Content, StringComparison.Ordinal);
        Assert.Contains("about Gudang, but that system cannot be reached right now", request.Messages[0].Content, StringComparison.Ordinal);
        Assert.Equal(Gudang, SavedReply().AnswerSource);
    }

    [Fact]
    public async Task A_follow_up_after_a_connector_answer_is_given_to_the_picker_with_that_connector()
    {
        var earlier = Conversation.Start("stok kardus?", T0.AddMinutes(-2));
        earlier.AddAssistantMessage(
            "Kardus tinggal 40.", DefaultModel, ReplyStats, T0.AddMinutes(-1), answerSource: Gudang);
        _conversations.Add(earlier);
        await _conversations.SaveChangesAsync(Ct);
        var model = ScriptedChatModel.Rounds([new ChatTextDelta("?"), new ChatCompleted(PickStats)], CallsTool(), Reply("Lakban tinggal 12."));

        var updates = await CollectAsync(await StartAsync(model, Connector(), "kalau lakban?", conversationId: earlier.Id));

        Assert.StartsWith("Previous answer source: gudang\n", model.Requests[0].Messages[^1].Content, StringComparison.Ordinal);
        Assert.Equal(new ReplySourceChosen(Gudang, AnswerSourceChosenBy.Fallback, "Gudang"), updates[0]);
    }

    [Fact]
    public async Task Plain_chat_is_told_about_the_connector()
    {
        var model = ScriptedChatModel.Rounds(Picked("biasa"), Reply("Absensi, karyawan dan stok gudang."));

        await CollectAsync(await StartAsync(model, Connector(), "bisa tanya apa saja?"));

        Assert.Contains(
            "\n- Gudang: Stock of goods in the warehouse, goods in and out.\n", model.Requests[1].Messages[0].Content, StringComparison.Ordinal);
    }

    private ConnectorAnswerSource Connector() => new(Warehouse, (_, _) => Task.FromResult<IChatToolbox?>(_tools));

    private static IReadOnlyList<ChatStreamUpdate> Picked(string label) =>
        [new ChatTextDelta($$"""{"sumber": "{{label}}"}"""), new ChatCompleted(PickStats)];

    /// <summary>A follow-up is checked against what it was rewritten into: "yang di rak 1" alone does not name the item.</summary>
    [Fact]
    public async Task A_tool_gets_the_question_as_the_model_got_it()
    {
        var earlier = Conversation.Start("stok kardus?", T0.AddMinutes(-2));
        earlier.AddAssistantMessage("Kardus tinggal 40.", DefaultModel, ReplyStats, T0.AddMinutes(-1), answerSource: Gudang);
        _conversations.Add(earlier);
        await _conversations.SaveChangesAsync(Ct);
        var model = ScriptedChatModel.Rounds([new ChatTextDelta("stok lakban berapa?"), new ChatCompleted(PickStats)], CallsTool(), Reply("Lakban tinggal 12."));

        await CollectAsync(await StartAsync(model, Connector(), "kalau lakban?", source: "gudang", conversationId: earlier.Id));

        Assert.Equal(new AskedQuestion("stok lakban berapa?", new DateOnly(2026, 12, 24)), Assert.Single(_tools.Questions));
    }

    [Fact]
    public async Task What_the_tool_really_ran_with_is_shown_and_saved()
    {
        var ranWith = new Dictionary<string, string> { ["barang"] = "BX-1" };
        var tools = new StubToolbox(ToolName, "kardus: 40") { RanWith = ranWith, LeavesOut = ["rak"] };
        var connector = new ConnectorAnswerSource(Warehouse, (_, _) => Task.FromResult<IChatToolbox?>(tools));

        var updates = await CollectAsync(await StartAsync(ScriptedChatModel.Rounds(CallsTool(), Reply("40.")), connector, "stok kardus?", source: "gudang"));

        var called = Assert.Single(updates.OfType<ReplyToolCalled>());
        Assert.Equal(ranWith, called.ToolCall.Arguments);
        Assert.Equal(["rak"], called.LeftOut);
        Assert.Equal(ranWith, Assert.Single(SavedReply().ToolCalls!).Arguments);
    }

    private static IReadOnlyList<ChatStreamUpdate> CallsTool() =>
        [new ChatToolCallRequested(new ChatToolCall(ToolName, new Dictionary<string, string> { ["barang"] = "kardus" })), new ChatCompleted(ReplyStats)];

    private static IReadOnlyList<ChatStreamUpdate> Reply(string text) =>
        [new ChatTextDelta(text), new ChatCompleted(ReplyStats)];

    private async Task<ChatTurns.ChatReply> StartAsync(
        ScriptedChatModel model, IAnswerSource connector, string message, string? source = null, Guid? conversationId = null) =>
        (await SendAsync(model, connector, message, source, conversationId)).Reply;

    private async Task<ChatTurns.ChatTurn> SendAsync(
        ScriptedChatModel model, IAnswerSource connector, string message, string? source = null, Guid? conversationId = null)
    {
        var handler = new ChatTurns(
            _conversations,
            model,
            new ChatActivity(),
            new KnowledgeSender(_documents, new FakeTextEmbedder(), new InMemoryKnowledgeIndex(), new KnowledgeOptions()),
            AttendanceTools.Empty(),
            EmployeesFile.Toolbox(hr: null, _clock),
            new ChatOptions
            {
                DefaultModel = DefaultModel,
                AllowedModels = [DefaultModel],
                SystemPrompt = SystemPrompt,
                ContextWindowTokens = 4096,
                ReplyTokenReserve = 1024,
                MaxMessageLength = 100,
            },
            _clock,
            connector);

        return await handler.StartAsync(new SendChatMessageCommand(conversationId, message, null, source), Ct);
    }

    private Message SavedReply() => _conversations.Conversations.Single().Messages[^1];

    private static async Task<List<ReplyUpdate>> CollectAsync(ChatTurns.ChatReply reply)
    {
        var updates = new List<ReplyUpdate>();
        await foreach (var update in reply.StreamAsync(Ct))
        {
            updates.Add(update);
        }

        return updates;
    }
}
