using PrivateAI.Chat.Application;
using PrivateAI.Chat.Application.GetConversation;
using PrivateAI.Chat.Application.GetLatestTables;
using PrivateAI.Chat.Application.Sources;
using PrivateAI.Chat.Domain;
using PrivateAI.SharedKernel.Chat;
using PrivateAI.SharedKernel.Tables;
using PrivateAI.SharedKernel.Tools;
using PrivateAI.Sources.Connectors;

namespace PrivateAI.UnitTests.Application.Conversations;

/// <summary>"Tampilkan data terbaru": the rows of an earlier reply, looked up again without the model.</summary>
public sealed class GetLatestTablesTests
{
    private const string Tool = "daftar_pesanan";
    private static readonly DateTimeOffset AskedAt = new(2026, 12, 30, 18, 30, 0, TimeSpan.Zero); // the 31st in Jakarta
    private static readonly DateTimeOffset Now = new(2027, 1, 2, 3, 0, 0, TimeSpan.Zero);
    private static readonly SourceId Orders = new("pesanan");
    private static readonly GenerationStats Stats = new(300, 20, TimeSpan.FromSeconds(1));
    private static readonly DataTable Rows = DataTable.Of([new("Nomor", TableColumnKind.Text)], [["P-1"], ["P-2"]]);

    private readonly InMemoryConversationRepository _conversations = new();
    private readonly RecordingToolRunLog _log = new();
    private readonly FixedTimeProvider _clock = new(Now) { Zone = TimeZoneInfo.CreateCustomTimeZone("WIB", TimeSpan.FromHours(7), "WIB", "WIB") };

    private StubToolbox? _tools = new(Tool, "data") { Table = Rows };

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    // --- Which replies have rows that can be fetched ---

    [Theory]
    [InlineData(Tool, true, 2, true)] // the user asked for a table of two rows
    [InlineData(Tool, false, 90, false)] // they wanted none
    [InlineData(Tool, null, 4, true)] // from before there were tables
    [InlineData(Tool, null, 3, false)]
    [InlineData("jumlah_pesanan", null, 90, false)] // 90 were counted, and the counts are in the text
    [InlineData("jumlah_pesanan", true, 90, true)] // per person, so not saved
    public async Task A_table_that_was_not_saved_can_be_fetched(string tool, bool? hadTable, int records, bool canBeFetched)
    {
        var (conversation, _) = Saved(Call(tool, records) with { HadTable = hadTable });

        var details = await new GetConversationHandler(_conversations, Sources(), _clock).Handle(new GetConversationQuery(conversation), Ct);

        Assert.Equal(canBeFetched, Assert.Single(details!.Messages[1].ToolCalls!).CanFetchRows);
    }

    [Fact]
    public void A_table_that_is_there_or_a_lookup_that_failed_has_nothing_to_fetch()
    {
        var saved = Call() with { HadTable = true, Table = Rows };
        var failed = new MessageToolCall(Tool, new Dictionary<string, string>(), Succeeded: false, RecordCount: 0) { HadTable = false };

        Assert.All([saved, failed], toolCall => Assert.False(Sources().Show(Orders, toolCall, new DateOnly(2026, 12, 31)).CanFetchRows));
        Assert.False(Sources().Show(Orders, Call() with { HadTable = true }, new DateOnly(2026, 12, 31), Rows).CanFetchRows);
    }

    // --- Fetching ---

    [Fact]
    public async Task The_lookup_runs_again_as_it_ran_on_the_day_it_was_asked()
    {
        var latest = await FetchAsync(Saved(Call() with { HadTable = true }));

        Assert.Equal((Now, new LatestTable(0, Rows)), (latest!.FetchedAt, Assert.Single(latest.Tables)));
        var (call, askedOn) = Assert.Single(_tools!.Again);
        Assert.Equal((Tool, "bulan ini", new DateOnly(2026, 12, 31)), (call.Name, call.Arguments["periode"], askedOn));
        Assert.Equal((Orders, ToolRunOutcome.Succeeded), (Assert.Single(_log.Runs).Source, _log.Runs[0].Outcome));
    }

    /// <summary>The reply stays what it was, and the rows are not kept this time either.</summary>
    [Fact]
    public async Task Nothing_is_saved()
    {
        var saved = Saved(Call() with { HadTable = true });

        await FetchAsync(saved);

        Assert.Equal(0, _conversations.SaveCount);
        Assert.Null(Assert.Single(_conversations.Conversations.Single().Messages[1].ToolCalls!).Table);
    }

    [Fact]
    public async Task Only_what_was_not_kept_is_looked_up_and_says_which_call_it_is_of()
    {
        var latest = await FetchAsync(Saved(Call() with { HadTable = false }, Call() with { HadTable = true }));

        Assert.Equal([1], latest!.Tables.Select(table => table.ToolCall));
        Assert.Single(_tools!.Again);
    }

    [Fact]
    public async Task Data_from_an_earlier_day_says_so()
    {
        _tools = new StubToolbox(Tool, "data") { Table = Rows, Details = new ToolRunDetails { DataAsOf = new DateOnly(2027, 1, 1) } };

        Assert.Equal([new LatestTable(0, Rows, DataAsOf: new DateOnly(2027, 1, 1))], (await FetchAsync(Saved(Call() with { HadTable = true })))!.Tables);
    }

    // --- When there is no table ---

    [Fact]
    public async Task What_went_wrong_is_said_instead_of_an_empty_table()
    {
        var reply = Saved(Call() with { HadTable = true });

        Assert.Equal(LatestTableProblem.SourceOff, await ProblemAsync(reply, Sources(isOn: false)));

        _tools = null;
        Assert.Equal(LatestTableProblem.Unavailable, await ProblemAsync(reply));

        _tools = new StubToolbox(Tool, "The system could not be reached.") { Succeeds = false };
        Assert.Equal(LatestTableProblem.Unavailable, await ProblemAsync(reply));

        _tools = new StubToolbox("daftar_kiriman", "data") { Table = Rows };
        Assert.Equal(LatestTableProblem.ToolGone, await ProblemAsync(reply));
        Assert.Empty(_tools.Again);

        _tools = new StubToolbox(Tool, "nothing");
        Assert.Equal(LatestTableProblem.NothingFound, await ProblemAsync(reply));
    }

    /// <summary>It may read data now, and change it after an update of its system.</summary>
    [Fact]
    public async Task A_tool_that_changes_data_is_not_run_again()
    {
        _tools = new StubToolbox(Tool, "deleted") { Table = Rows, Effect = ToolEffect.ChangesData };

        Assert.Equal(LatestTableProblem.Unavailable, await ProblemAsync(Saved(Call() with { HadTable = true })));
        Assert.Empty(_tools.Again);
        Assert.Equal(ToolRunOutcome.Refused, Assert.Single(_log.Runs).Outcome);
    }

    [Fact]
    public async Task A_reply_that_looked_nothing_up_has_no_tables()
    {
        var (conversation, reply) = Saved();

        Assert.Empty((await FetchAsync((conversation, reply)))!.Tables);
    }

    [Fact]
    public async Task A_reply_that_does_not_exist_is_not_found()
    {
        var (conversation, reply) = Saved(Call() with { HadTable = true });

        Assert.Null(await FetchAsync((conversation, Guid.NewGuid())));
        Assert.Null(await FetchAsync((Guid.NewGuid(), reply)));
        Assert.Empty(_tools!.Again);
    }

    private static MessageToolCall Call(string tool = Tool, int records = 2) =>
        new(tool, new Dictionary<string, string> { ["periode"] = "bulan ini" }, Succeeded: true, records);

    private (Guid Conversation, Guid Reply) Saved(params MessageToolCall[] toolCalls)
    {
        var conversation = Conversation.Start("pesanan bulan ini?", AskedAt);
        var reply = conversation.AddAssistantMessage("Ini pesanannya.", "llama", Stats, AskedAt, toolCalls: toolCalls, answerSource: Orders);
        _conversations.Seed(conversation);
        return (conversation.Id, reply.Id);
    }

    private AnswerSources Sources(bool isOn = true) => new(
        [
            new ChatSource(),
            new ConnectorAnswerSource(
                new ConnectorSource(Orders.Value, "Pesanan", "Orders.", []), (_, _) => Task.FromResult<IChatToolbox?>(_tools), new ListsWith(Tool)),
        ],
        isOn ? AnswerSourceSettings.Standard : AnswerSourceSettings.Standard with { TurnedOff = new HashSet<SourceId> { Orders } });

    private async Task<LatestTables?> FetchAsync((Guid Conversation, Guid Message) reply, AnswerSources? sources = null) =>
        await new GetLatestTablesHandler(_conversations, sources ?? Sources(), new ToolRunner([_log], _clock), _clock)
            .Handle(new GetLatestTablesQuery(reply.Conversation, reply.Message), Ct);

    private async Task<LatestTableProblem?> ProblemAsync((Guid, Guid) reply, AnswerSources? sources = null)
    {
        var table = Assert.Single((await FetchAsync(reply, sources))!.Tables);
        Assert.Null(table.Table);
        return table.Problem;
    }

    private sealed class ListsWith(string tool) : ILookupView
    {
        public LookupText? Describe(Lookup lookup) => LookupText.AsCalled(lookup);

        public int? PlaceOf(string value) => null;

        public bool ListsRecords(string name) => name == tool;
    }
}
