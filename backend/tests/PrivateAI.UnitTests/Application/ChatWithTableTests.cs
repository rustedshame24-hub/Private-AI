using PrivateAI.Chat.Application;
using PrivateAI.Chat.Application.SendChatMessage;
using PrivateAI.Chat.Application.WriteReply;
using PrivateAI.Chat.Domain;
using PrivateAI.Knowledge.Application;
using PrivateAI.SharedKernel.Charts;
using PrivateAI.SharedKernel.Chat;
using PrivateAI.SharedKernel.Tables;
using PrivateAI.SharedKernel.Tools;
using PrivateAI.Sources.Connectors;
using PrivateAI.UnitTests.Application.Attendance;
using PrivateAI.UnitTests.Application.Connectors.Rest;
using PrivateAI.UnitTests.Application.Knowledge;

namespace PrivateAI.UnitTests.Application;

/// <summary>
/// The rows of a system in a table above the reply, filled in by code: when there is one, and what is kept of it. The system here is
/// made up ("gudang"), as it is the same for every one.
/// </summary>
public sealed class ChatWithTableTests
{
    private const string Model = "llama3.1:8b-instruct-q4_K_M";
    private const string ToolName = "cek_stok";

    private static readonly DateTimeOffset T0 = new(2026, 12, 24, 9, 0, 0, TimeSpan.Zero);
    private static readonly GenerationStats Stats = new(promptTokens: 300, completionTokens: 20, duration: TimeSpan.FromSeconds(1));
    private static readonly MessageChart Pie = new(ChartKind.Pie, "Stok per rak", ["A"], [new ChartSeries("Stok", [4])]);

    private readonly InMemoryConversationRepository _conversations = new();
    private readonly InMemoryKnowledgeDocumentRepository _documents = new();
    private readonly FixedTimeProvider _clock = new(T0);

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private MessageToolCall SavedCall => Assert.Single(_conversations.Conversations.Single().Messages[^1].ToolCalls!);

    [Fact]
    public async Task From_four_rows_the_table_is_shown_before_the_reply_and_with_the_finished_one()
    {
        var table = Rows(4);

        var updates = await AskAsync("stok apa saja?", new StubToolbox(ToolName, "data") { Table = table });

        Assert.Same(table, Assert.Single(updates.OfType<ReplyToolCalled>()).Shown.Table);
        Assert.Same(table, Assert.Single(Assert.IsType<ReplyFinished>(updates[^1]).ToolCalls!).Table);
        Assert.True(updates.FindIndex(update => update is ReplyToolCalled) < updates.FindIndex(update => update is ReplyText));
    }

    /// <summary>The rows of a system can be about anyone; that there was a table is all that is kept.</summary>
    [Fact]
    public async Task The_rows_of_a_list_are_not_saved()
    {
        await AskAsync("stok apa saja?", new StubToolbox(ToolName, "data") { Table = Rows(4) });

        Assert.Equal((true, null), (SavedCall.HadTable, SavedCall.Table));
    }

    [Fact]
    public async Task Counts_that_name_nobody_are_saved()
    {
        var counts = Rows(4) with { MayBeSaved = true };

        await AskAsync("stok per rak?", new StubToolbox(ToolName, "data") { Table = counts });

        Assert.Equal((true, counts), (SavedCall.HadTable, SavedCall.Table));
    }

    [Theory]
    [InlineData("stok apa saja?", 3, false, false)]
    [InlineData("bikin tabel stok", 1, false, true)]
    [InlineData("stok apa saja? jangan pakai tabel", 40, false, false)]
    [InlineData("grafik stok per rak", 4, true, false)] // its numbers are in the chart
    [InlineData("grafik dan tabel stok per rak", 4, true, true)]
    public async Task What_the_user_asks_for_goes_before_how_many_rows_there_are(string message, int rows, bool withChart, bool shown)
    {
        var updates = await AskAsync(message, new StubToolbox(ToolName, "data") { Table = Rows(rows), Chart = withChart ? Pie : null });

        Assert.Equal(shown, Assert.Single(updates.OfType<ReplyToolCalled>()).Shown.Table is not null);
        Assert.Equal(shown, SavedCall.HadTable);
    }

    private static DataTable Rows(int count) =>
        DataTable.Of([new("Barang", TableColumnKind.Text), new("Stok", TableColumnKind.Number)], [.. Enumerable.Range(1, count).Select(number => new[] { $"B-{number}", $"{number * 10}" })]);

    private Task<List<ReplyUpdate>> AskAsync(string message, StubToolbox tools) => AskAsync(message, tools, "Ada beberapa barang.");

    private async Task<List<ReplyUpdate>> AskAsync(string message, StubToolbox tools, params string[] answer)
    {
        var model = ScriptedChatModel.Rounds(
            [new ChatToolCallRequested(new ChatToolCall(ToolName, new Dictionary<string, string>())), new ChatCompleted(Stats)],
            [.. answer.Select(piece => new ChatTextDelta(piece)), new ChatCompleted(Stats)]);
        var chat = new ChatTurns(
            _conversations,
            model,
            new ChatActivity(),
            new KnowledgeSender(_documents, new FakeTextEmbedder(), new InMemoryKnowledgeIndex(), new KnowledgeOptions()),
            AttendanceTools.Empty(),
            EmployeesFile.Toolbox(hr: null, _clock),
            new ChatOptions { DefaultModel = Model, AllowedModels = [Model], SystemPrompt = "Kamu asisten.", ContextWindowTokens = 4096, ReplyTokenReserve = 1024, MaxMessageLength = 100 },
            _clock,
            new ConnectorAnswerSource(new ConnectorSource("gudang", "Gudang", "Stock of goods.", []), (_, _) => Task.FromResult<IChatToolbox?>(tools)));
        var updates = new List<ReplyUpdate>();
        await foreach (var update in (await chat.StartAsync(new SendChatMessageCommand(null, message, null, "gudang"), Ct)).Reply.StreamAsync(Ct))
        {
            updates.Add(update);
        }

        return updates;
    }
}
