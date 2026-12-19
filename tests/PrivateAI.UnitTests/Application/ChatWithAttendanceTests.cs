using PrivateAI.Application.Attendance;
using PrivateAI.Application.Chat;
using PrivateAI.Application.Knowledge;
using PrivateAI.Domain.Conversations;
using PrivateAI.UnitTests.Application.Attendance;
using PrivateAI.UnitTests.Application.Knowledge;
using static PrivateAI.UnitTests.Application.Attendance.People;

namespace PrivateAI.UnitTests.Application;

/// <summary>
/// Chat with "Data absensi" on: in a first round the model may call the attendance tools; the application runs
/// them against the HR system; in a second round, without tools, the model answers from the results, which are
/// given to it as data in its instructions (as document passages are for useKnowledge).
/// </summary>
public sealed class ChatWithAttendanceTests
{
    private const string DefaultModel = "llama3.1:8b-instruct-q4_K_M";
    private const string SystemPrompt = "Kamu asisten.";

    // Noon UTC, so the local date is the same in every time zone the tests may run in.
    private static readonly DateTimeOffset Now = new(2026, 12, 18, 12, 0, 0, TimeSpan.Zero);
    private static readonly GenerationStats RoundStats = new(promptTokens: 500, completionTokens: 20, duration: TimeSpan.FromSeconds(1));

    private readonly InMemoryConversationRepository _conversations = new();
    private readonly FakeAttendanceSource _hr = new();
    private readonly FixedTimeProvider _clock = new(Now);

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Without_attendance_no_tools_are_offered_and_the_reply_has_no_tool_calls()
    {
        var model = ScriptedChatModel.Replying(RoundStats, "Halo!");

        await CollectAsync(await StartAsync(model, "Halo", useAttendance: false));

        Assert.Null(model.LastRequest!.Tools);
        Assert.Equal(SystemPrompt, model.LastRequest.Messages[0].Content);
        Assert.Null(SavedReply().ToolCalls);
    }

    [Fact]
    public async Task With_attendance_the_tools_and_how_to_use_them_are_given_to_the_model()
    {
        var model = ScriptedChatModel.Replying(RoundStats, "Halo!");

        await CollectAsync(await StartAsync(model, "Halo"));

        var request = model.LastRequest!;
        Assert.Equal(
            [AttendanceToolbox.SearchToolName, AttendanceToolbox.SummaryToolName, AttendanceToolbox.ChartToolName, AttendanceToolbox.HelpToolName],
            request.Tools!.Select(tool => tool.Name));
        var system = request.Messages[0].Content;
        Assert.StartsWith(SystemPrompt, system, StringComparison.Ordinal);
        Assert.Contains("Today is 2026-12-18", system, StringComparison.Ordinal);
        Assert.Contains(AttendanceToolbox.SearchToolName, system, StringComparison.Ordinal);
        Assert.Contains("Examples:", system, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Tools_offered_but_not_used_are_saved_as_an_empty_list()
    {
        await CollectAsync(await StartAsync(ScriptedChatModel.Replying(RoundStats, "Halo!"), "Halo"));

        Assert.Empty(SavedReply().ToolCalls!);
    }

    [Fact]
    public async Task A_tool_call_is_run_and_the_model_answers_from_its_result_in_a_round_without_tools()
    {
        _hr.Records.Add(Budi(2, clockIn: "08:25", clockOut: "17:20"));
        var call = SearchCall(("karyawan", "K-001"), ("dari", "2026-12-02"), ("sampai", "2026-12-02"));
        var model = ScriptedChatModel.Rounds(
            [new ChatToolCallRequested(call), new ChatCompleted(RoundStats)],
            [new ChatTextDelta("Budi masuk 08:25, "), new ChatTextDelta("terlambat."), new ChatCompleted(RoundStats)]);

        var updates = await CollectAsync(await StartAsync(model, "Absensi nik K-001 tanggal 2 Desember 2026?"));

        Assert.Equal(new AttendanceLookup("K-001", null, null, December(2), December(2)), Assert.Single(_hr.Lookups));
        Assert.Equal(2, model.Requests.Count);
        var answerRound = model.Requests[1];
        Assert.Null(answerRound.Tools);
        Assert.Equal(model.Requests[0].Messages.Skip(1), answerRound.Messages.Skip(1)); // same history and question, no tool turns
        var system = answerRound.Messages[0].Content;
        Assert.StartsWith(SystemPrompt, system, StringComparison.Ordinal);
        Assert.Contains("<attendance_data>", system, StringComparison.Ordinal);
        Assert.Contains("Budi Santoso (K-001, Produksi) Hadir, terlambat; masuk 08:25, pulang 17:20.", system, StringComparison.Ordinal);
        Assert.DoesNotContain("Examples:", system, StringComparison.Ordinal);

        var used = Assert.IsType<ReplyToolCalled>(updates[0]).ToolCall;
        Assert.Equal((AttendanceToolbox.SearchToolName, true, 1), (used.Name, used.Succeeded, used.RecordCount));
        Assert.Equal("K-001", used.Arguments["karyawan"]);
        Assert.Equal(["Budi masuk 08:25, ", "terlambat."], updates.OfType<ReplyText>().Select(text => text.Text));
    }

    [Fact]
    public async Task A_chart_drawn_by_a_tool_is_reported_with_the_tool_call_and_saved_with_the_reply()
    {
        _hr.Records.AddRange([Budi(1), Siti(1, AttendanceStatus.Sick)]);
        var call = new ChatToolCall(
            AttendanceToolbox.ChartToolName,
            new Dictionary<string, string> { ["dari"] = "2026-12-01", ["sampai"] = "2026-12-31", ["jenis"] = "pie" });
        var model = ScriptedChatModel.Rounds(
            [new ChatToolCallRequested(call), new ChatCompleted(RoundStats)],
            [new ChatTextDelta("Satu hadir, satu sakit."), new ChatCompleted(RoundStats)]);

        var updates = await CollectAsync(await StartAsync(model, "Buat pie chart status absensi Desember 2026"));

        var reported = Assert.IsType<ReplyToolCalled>(updates[0]).ToolCall.Chart;
        Assert.Equal([1, 1, 0], Assert.Single(reported!.Series).Values);
        Assert.Same(reported, Assert.Single(SavedReply().ToolCalls!).Chart);
        Assert.Contains("- Sakit: 1", model.Requests[1].Messages[0].Content, StringComparison.Ordinal);
    }

    [Fact]
    public async Task The_saved_reply_keeps_the_answer_the_tools_used_and_the_cost_of_every_round()
    {
        _hr.Records.Add(Budi(2));
        var model = ScriptedChatModel.Rounds(
            [new ChatToolCallRequested(SearchCall(("karyawan", "K-001"), ("dari", "2026-12-02"))), new ChatCompleted(RoundStats)],
            [new ChatTextDelta("Hadir."), new ChatCompleted(RoundStats)]);

        await CollectAsync(await StartAsync(model, "Absensi K-001 2 Desember?"));

        var reply = SavedReply();
        Assert.Equal("Hadir.", reply.Content);
        Assert.Equal(AttendanceToolbox.SearchToolName, Assert.Single(reply.ToolCalls!).Name);
        Assert.Equal((1000, 40, TimeSpan.FromSeconds(2)), (reply.Stats!.PromptTokens, reply.Stats.CompletionTokens, reply.Stats.Duration));
    }

    [Fact]
    public async Task An_HR_outage_is_passed_to_the_model_which_still_answers()
    {
        _hr.Failure = new AttendanceSourceException(AttendanceSourceError.Unavailable, "The HR system is not reachable.");
        var model = ScriptedChatModel.Rounds(
            [new ChatToolCallRequested(SearchCall(("dari", "2026-12-02"))), new ChatCompleted(RoundStats)],
            [new ChatTextDelta("Data absensi sedang tidak tersedia."), new ChatCompleted(RoundStats)]);

        var updates = await CollectAsync(await StartAsync(model, "Siapa yang sakit tanggal 2?"));

        Assert.False(Assert.IsType<ReplyToolCalled>(updates[0]).ToolCall.Succeeded);
        Assert.Contains("not reachable", model.Requests[1].Messages[0].Content, StringComparison.Ordinal);
        Assert.Equal("Data absensi sedang tidak tersedia.", SavedReply().Content);
    }

    [Fact]
    public async Task Several_tool_calls_in_one_round_all_run_and_all_results_reach_the_answer_round()
    {
        _hr.Records.AddRange([Budi(2, clockIn: "08:25"), Siti(3, AttendanceStatus.Sick)]);
        var model = ScriptedChatModel.Rounds(
            [
                new ChatToolCallRequested(SearchCall(("karyawan", "K-001"), ("dari", "2026-12-02"))),
                new ChatToolCallRequested(new ChatToolCall(AttendanceToolbox.SummaryToolName, new Dictionary<string, string> { ["dari"] = "2026-12-01", ["sampai"] = "2026-12-04" })),
                new ChatCompleted(RoundStats),
            ],
            [new ChatTextDelta("Budi terlambat, Siti sakit."), new ChatCompleted(RoundStats)]);

        var updates = await CollectAsync(await StartAsync(model, "Budi tanggal 2 dan siapa yang sakit minggu itu?"));

        Assert.Equal(2, updates.OfType<ReplyToolCalled>().Count());
        Assert.Equal(2, _hr.Lookups.Count);
        var system = model.Requests[1].Messages[0].Content;
        Assert.Contains("masuk 08:25", system, StringComparison.Ordinal);
        Assert.Contains("Attendance summary", system, StringComparison.Ordinal);
        Assert.Equal(2, SavedReply().ToolCalls!.Count);
    }

    [Fact]
    public async Task Tool_calls_in_the_answer_round_are_ignored()
    {
        var model = ScriptedChatModel.Rounds(
            [new ChatToolCallRequested(SearchCall(("dari", "2026-12-01"))), new ChatCompleted(RoundStats)],
            [new ChatTextDelta("Tidak ada data."), new ChatToolCallRequested(SearchCall(("dari", "2026-12-02"))), new ChatCompleted(RoundStats)]);

        await CollectAsync(await StartAsync(model, "Absensi tanggal 1?"));

        Assert.Equal(2, model.Requests.Count);
        Assert.Single(_hr.Lookups);
        Assert.Single(SavedReply().ToolCalls!);
        Assert.Equal("Tidak ada data.", SavedReply().Content);
    }

    [Fact]
    public async Task Tool_calls_in_a_round_without_tools_are_ignored()
    {
        var model = ScriptedChatModel.Rounds(
            [new ChatTextDelta("Halo!"), new ChatToolCallRequested(SearchCall(("dari", "2026-12-01"))), new ChatCompleted(RoundStats)]);

        await CollectAsync(await StartAsync(model, "Halo", useAttendance: false));

        Assert.Single(model.Requests);
        Assert.Empty(_hr.Lookups);
        Assert.Equal("Halo!", SavedReply().Content);
    }

    [Fact]
    public async Task Room_is_kept_in_the_context_window_for_the_tools_and_their_results()
    {
        var conversation = Conversation.Start(new string('a', 3000), Now);
        conversation.AddAssistantMessage(new string('b', 3000), DefaultModel, RoundStats, Now);
        _conversations.Seed(conversation);

        var withoutTools = ScriptedChatModel.Replying(RoundStats, "Oke.");
        await CollectAsync(await StartAsync(withoutTools, "Lanjut?", useAttendance: false, conversationId: conversation.Id));
        var withTools = ScriptedChatModel.Replying(RoundStats, "Oke.");
        await CollectAsync(await StartAsync(withTools, "Lanjut?", conversationId: conversation.Id));

        // 3072 tokens for system prompt + history: both old messages fit without tools; with the tools'
        // definitions and up to 40 result lines reserved, the oldest one is left out.
        Assert.Contains(withoutTools.LastRequest!.Messages, turn => turn.Content == new string('a', 3000));
        Assert.DoesNotContain(withTools.LastRequest!.Messages, turn => turn.Content == new string('a', 3000));
    }

    [Fact]
    public async Task Documents_and_attendance_cannot_be_used_together()
    {
        var model = ScriptedChatModel.Replying(RoundStats, "x");

        var outcome = await CreateHandler(model).StartAsync(
            new SendChatMessageCommand(null, "Halo", null, UseKnowledge: true, UseAttendance: true), Ct);

        Assert.Equal("useAttendance", Assert.IsType<InvalidChatInput>(outcome).Field);
        Assert.Null(model.LastRequest);
        Assert.Equal(0, _conversations.SaveCount);
    }

    private static ChatToolCall SearchCall(params (string Name, string Value)[] arguments) =>
        new(AttendanceToolbox.SearchToolName, arguments.ToDictionary(argument => argument.Name, argument => argument.Value));

    private async Task<PendingReply> StartAsync(
        ScriptedChatModel model, string message, bool useAttendance = true, Guid? conversationId = null)
    {
        var outcome = await CreateHandler(model).StartAsync(
            new SendChatMessageCommand(conversationId, message, null, UseAttendance: useAttendance), Ct);
        return Assert.IsType<ReplyStarted>(outcome).Reply;
    }

    private SendChatMessageHandler CreateHandler(ScriptedChatModel model) =>
        new(
            _conversations,
            model,
            new ChatActivity(),
            new SearchKnowledgeHandler(
                new InMemoryKnowledgeDocumentRepository(), new FakeTextEmbedder(), new InMemoryKnowledgeIndex(), new KnowledgeOptions()),
            new AttendanceToolbox(_hr, new AttendanceOptions()),
            new ChatOptions
            {
                DefaultModel = DefaultModel,
                AllowedModels = [DefaultModel],
                SystemPrompt = SystemPrompt,
                ContextWindowTokens = 4096,
                ReplyTokenReserve = 1024,
                MaxMessageLength = 100,
            },
            new KnowledgeOptions(),
            _clock);

    private Message SavedReply() => _conversations.Conversations.Single().Messages[^1];

    private static async Task<List<ReplyUpdate>> CollectAsync(PendingReply reply)
    {
        var updates = new List<ReplyUpdate>();
        await foreach (var update in reply.StreamAsync(Ct))
        {
            updates.Add(update);
        }

        return updates;
    }
}
