using System.Security.Cryptography;
using System.Text;
using PrivateAI.Chat.Application;
using PrivateAI.Chat.Application.SendChatMessage;
using PrivateAI.Chat.Application.WriteReply;
using PrivateAI.Chat.Domain;
using PrivateAI.SharedKernel.Charts;
using PrivateAI.SharedKernel.Chat;
using PrivateAI.SharedKernel.Tools;
using PrivateAI.Sources.Connectors;
using PrivateAI.UnitTests.Application.Attendance;
using PrivateAI.UnitTests.Application.Connectors.Rest;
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
    private readonly FakeAttendanceFeed _hr = new();
    private readonly FakeEmployeeFeed _employees = new();
    private readonly FixedTimeProvider _clock = new(Now);

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Without_attendance_no_tools_are_offered_and_the_reply_has_no_tool_calls()
    {
        var model = ScriptedChatModel.Replying(RoundStats, "Halo!");

        await CollectAsync(await StartAsync(model, "Halo", useAttendance: false));

        Assert.Null(model.LastRequest!.Tools);
        Assert.StartsWith(SystemPrompt, model.LastRequest.Messages[0].Content, StringComparison.Ordinal);
        Assert.Null(SavedReply().ToolCalls);
    }

    [Fact]
    public async Task With_attendance_the_tools_and_how_to_use_them_are_given_to_the_model()
    {
        var model = ScriptedChatModel.Replying(RoundStats, "Halo!");

        await CollectAsync(await StartAsync(model, "Halo"));

        var request = model.LastRequest!;
        Assert.Equal(
            [AttendanceTools.DataTool, AttendanceTools.CountTool, AttendanceTools.HelpTool],
            request.Tools!.Select(tool => tool.Name));
        var system = request.Messages[0].Content;
        Assert.StartsWith(SystemPrompt, system, StringComparison.Ordinal);
        Assert.Contains("Today is 2026-12-18", system, StringComparison.Ordinal);
        Assert.Contains(AttendanceTools.DataTool, system, StringComparison.Ordinal);
        Assert.Contains("Examples:", system, StringComparison.Ordinal);
        Assert.DoesNotContain(EmployeesFile.ListTool, system, StringComparison.Ordinal);
    }

    [Fact]
    public async Task With_employees_only_the_employee_tools_and_how_to_use_them_are_given_to_the_model()
    {
        var model = ScriptedChatModel.Replying(RoundStats, "Halo!");

        await CollectAsync(await StartAsync(model, "Halo", useAttendance: false, useEmployees: true));

        var request = model.LastRequest!;
        Assert.Equal(
            [EmployeesFile.ListTool, EmployeesFile.CountTool, EmployeesFile.HelpTool],
            request.Tools!.Select(tool => tool.Name));
        var system = request.Messages[0].Content;
        Assert.StartsWith(SystemPrompt, system, StringComparison.Ordinal);
        Assert.Contains(EmployeesFile.ListTool, system, StringComparison.Ordinal);
        Assert.DoesNotContain(AttendanceTools.DataTool, system, StringComparison.Ordinal);
    }

    [Fact]
    public async Task An_employee_question_is_answered_from_employee_data()
    {
        _employees.Employees.AddRange([Attendance.Employees.Budi, Attendance.Employees.Siti]);
        var call = new ChatToolCall(EmployeesFile.ListTool, new Dictionary<string, string> { ["karyawan"] = "K-002" });
        var model = ScriptedChatModel.Rounds(
            [new ChatToolCallRequested(call), new ChatCompleted(RoundStats)],
            [new ChatTextDelta("Siti Aminah, Produksi."), new ChatCompleted(RoundStats)]);

        var updates = await CollectAsync(await StartAsync(model, "data karyawan K-002", useAttendance: false, useEmployees: true));

        Assert.Equal(1, _employees.Fetches);
        Assert.Empty(_hr.Fetches);
        var system = model.Requests[1].Messages[0].Content;
        Assert.Contains("<employee_data>", system, StringComparison.Ordinal);
        Assert.Contains("Siti Aminah (NIK K-002), Produksi", system, StringComparison.Ordinal);
        Assert.DoesNotContain("<attendance_data>", system, StringComparison.Ordinal);
        var used = Assert.IsType<ReplyToolCalled>(updates[1]).ToolCall;
        Assert.Equal((EmployeesFile.ListTool, true, 1), (used.Name, used.Succeeded, used.RecordCount));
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

        Assert.Equal([(December(1), December(31))], _hr.Fetches); // the whole month, kept for the day
        Assert.Equal(2, model.Requests.Count);
        var answerRound = model.Requests[1];
        Assert.Null(answerRound.Tools);
        Assert.Equal(model.Requests[0].Messages.Skip(1), answerRound.Messages.Skip(1)); // same history and question, no tool turns
        var system = answerRound.Messages[0].Content;
        Assert.StartsWith(SystemPrompt, system, StringComparison.Ordinal);
        Assert.Contains("<attendance_data>", system, StringComparison.Ordinal);
        Assert.Contains("- 2026-12-02: Budi Santoso (K-001, Produksi) Hadir, terlambat; masuk 08:25, pulang 17:20", system, StringComparison.Ordinal);
        Assert.DoesNotContain("Examples:", system, StringComparison.Ordinal);

        var used = Assert.IsType<ReplyToolCalled>(updates[1]).ToolCall;
        Assert.Equal((AttendanceTools.DataTool, true, 1), (used.Name, used.Succeeded, used.RecordCount));
        Assert.Equal("K-001", used.Arguments["karyawan"]);
        Assert.Equal(["Budi masuk 08:25, ", "terlambat."], updates.OfType<ReplyText>().Select(text => text.Text));
    }

    [Fact]
    public async Task A_chart_drawn_by_a_tool_is_reported_with_the_tool_call_and_saved_with_the_reply()
    {
        _hr.Records.AddRange([Budi(1), Siti(1, AttendanceStatus.Sick)]);
        var call = new ChatToolCall(
            AttendanceTools.CountTool,
            new Dictionary<string, string> { ["dari"] = "2026-12-01", ["sampai"] = "2026-12-31", ["jenis"] = "pie" });
        var model = ScriptedChatModel.Rounds(
            [new ChatToolCallRequested(call), new ChatCompleted(RoundStats)],
            [new ChatTextDelta("Satu hadir, satu sakit."), new ChatCompleted(RoundStats)]);

        var updates = await CollectAsync(await StartAsync(model, "Buat pie chart status absensi Desember 2026"));

        var reported = Assert.IsType<ReplyToolCalled>(updates[1]).ToolCall.Chart;
        Assert.Equal([1, 1], Assert.Single(reported!.Series).Values);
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
        Assert.Equal(AttendanceTools.DataTool, Assert.Single(reply.ToolCalls!).Name);
        Assert.Equal((1000, 40, TimeSpan.FromSeconds(2)), (reply.Stats!.PromptTokens, reply.Stats.CompletionTokens, reply.Stats.Duration));
    }

    [Fact]
    public async Task An_HR_outage_is_passed_to_the_model_which_still_answers()
    {
        _hr.Failure = new RemoteToolServerException(RemoteToolServerError.Unreachable, "The HR system is not reachable.");
        var model = ScriptedChatModel.Rounds(
            [new ChatToolCallRequested(SearchCall(("dari", "2026-12-02"))), new ChatCompleted(RoundStats)],
            [new ChatTextDelta("Data absensi sedang tidak tersedia."), new ChatCompleted(RoundStats)]);

        var updates = await CollectAsync(await StartAsync(model, "Siapa yang sakit tanggal 2?"));

        Assert.False(Assert.IsType<ReplyToolCalled>(updates[1]).ToolCall.Succeeded);
        Assert.Contains("The HR system could not be asked.", model.Requests[1].Messages[0].Content, StringComparison.Ordinal);
        Assert.Equal("Data absensi sedang tidak tersedia.", SavedReply().Content);
    }

    [Fact]
    public async Task Several_tool_calls_in_one_round_all_run_and_all_results_reach_the_answer_round()
    {
        _hr.Records.AddRange([Budi(2, clockIn: "08:25"), Siti(3, AttendanceStatus.Sick)]);
        var model = ScriptedChatModel.Rounds(
            [
                new ChatToolCallRequested(SearchCall(("karyawan", "K-001"), ("dari", "2026-12-02"))),
                new ChatToolCallRequested(new ChatToolCall(AttendanceTools.CountTool, new Dictionary<string, string> { ["dari"] = "2026-12-01", ["sampai"] = "2026-12-04", ["per"] = "karyawan" })),
                new ChatCompleted(RoundStats),
            ],
            [new ChatTextDelta("Budi terlambat, Siti sakit."), new ChatCompleted(RoundStats)]);

        var updates = await CollectAsync(await StartAsync(model, "Budi tanggal 2 dan siapa yang sakit minggu itu?"));

        Assert.Equal(2, updates.OfType<ReplyToolCalled>().Count());
        Assert.Single(_hr.Fetches); // both from December's copy
        var system = model.Requests[1].Messages[0].Content;
        Assert.Contains("masuk 08:25", system, StringComparison.Ordinal);
        Assert.Contains("Attendance records per karyawan", system, StringComparison.Ordinal);
        Assert.Equal(2, SavedReply().ToolCalls!.Count);
    }

    /// <summary>Measured with qwen3:8b: bars per department and status were asked with one call per status, which all come down to the same one.</summary>
    [Fact]
    public async Task Calls_that_come_down_to_the_same_are_shown_and_answered_once()
    {
        _hr.Records.AddRange([Budi(2, clockIn: "08:25"), Siti(3, AttendanceStatus.Sick)]);
        ChatToolCallRequested PerStatus(string status) => new(new ChatToolCall(AttendanceTools.CountTool, new Dictionary<string, string>
        {
            ["dari"] = "2026-12-01", ["sampai"] = "2026-12-04", ["per"] = "dept", ["status"] = status, ["jenis"] = "groupedBar",
        }));
        var model = ScriptedChatModel.Rounds(
            [PerStatus("hadir"), PerStatus("sakit"), new ChatCompleted(RoundStats)],
            [new ChatTextDelta("Grafiknya per status."), new ChatCompleted(RoundStats)]);

        var updates = await CollectAsync(await StartAsync(model, "grafik batang berdampingan status absensi per departemen 1 sampai 4 Desember 2026"));

        Assert.Equal(ChartKind.GroupedBar, Assert.Single(updates.OfType<ReplyToolCalled>()).ToolCall.Chart!.Kind);
        Assert.Single(SavedReply().ToolCalls!);
        Assert.Equal(2, model.Requests[1].Messages[0].Content.Split("A grouped bar chart").Length);
    }

    [Fact]
    public async Task Tool_calls_in_the_answer_round_are_ignored()
    {
        var model = ScriptedChatModel.Rounds(
            [new ChatToolCallRequested(SearchCall(("dari", "2026-12-01"))), new ChatCompleted(RoundStats)],
            [new ChatTextDelta("Tidak ada data."), new ChatToolCallRequested(SearchCall(("dari", "2026-12-02"))), new ChatCompleted(RoundStats)]);

        await CollectAsync(await StartAsync(model, "Absensi tanggal 1?"));

        Assert.Equal(2, model.Requests.Count);
        Assert.Single(_hr.Fetches);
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
        Assert.Empty(_hr.Fetches);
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

        // 3072 tokens for system prompt + history: both old messages fit without tools. With tools, the rounds that
        // offer them get the question alone, so the room stays free for the tools' definitions and their results.
        Assert.Contains(withoutTools.LastRequest!.Messages, turn => turn.Content == new string('a', 3000));
        Assert.All(withTools.Requests.Where(request => request.Tools is not null), request => Assert.Equal(2, request.Messages.Count));
    }

    [Fact]
    public async Task A_follow_up_is_rewritten_from_the_last_question_alone_and_only_its_start()
    {
        // Measured: after a 14-record answer, the history left beside the tools' reserved room was empty, so
        // "bikin pie untuk november 2026" was never rewritten and lost K-002 (2 of 2). Who and when are in the
        // user's question, so only that is given, cut.
        var conversation = SeedConversation("pertanyaan satu", "jawaban satu");
        conversation.AddUserMessage(new string('b', 3000), Now);
        conversation.AddAssistantMessage("jawaban dua", DefaultModel, RoundStats, Now, answerSource: AttendanceFile.Id);
        var model = ScriptedChatModel.Replying(RoundStats, "Oke.");

        await CollectAsync(await StartAsync(model, "bikin pie", conversationId: conversation.Id));

        Assert.Equal($"Earlier messages:\nUser: {new string('b', 400)}…\n\nLast message: bikin pie", model.Requests[0].Messages[^1].Content);
    }

    /// <summary>
    /// Measured in R2b, 3 of 10: "yang prioritas tinggi aja" after "kalau di M-03?" lost M-03, as the model was given the three
    /// messages as typed and had to complete the one before the last by itself.
    /// </summary>
    [Fact]
    public async Task A_follow_up_of_a_follow_up_goes_on_from_the_completed_question()
    {
        var conversation = SeedConversation("siapa yang terlambat bulan desember 2026?", "Budi.");
        var first = ScriptedChatModel.Rounds(
            [new ChatTextDelta("semua status absensi bulan desember 2026"), new ChatCompleted(RoundStats)],
            [new ChatTextDelta("Oke."), new ChatCompleted(RoundStats)]);
        await CollectAsync(await StartAsync(first, "kalau semua status absensi?", conversationId: conversation.Id));

        Assert.Equal("kalau semua status absensi?", conversation.Messages[^2].Content);
        Assert.Equal("semua status absensi bulan desember 2026", conversation.Messages[^2].StandaloneQuestion);

        var second = ScriptedChatModel.Replying(RoundStats, "dalam chart pie semua status absensi bulan desember 2026");
        await CollectAsync(await StartAsync(second, "dalam chart pie", conversationId: conversation.Id));

        Assert.Equal(
            "Earlier messages:\nUser: semua status absensi bulan desember 2026\n\nLast message: dalam chart pie", second.Requests[0].Messages[^1].Content);
    }

    /// <summary>"Ada pilihan chart apa aja?" is asked to choose one, and the chart is still about the data before it.</summary>
    [Fact]
    public async Task A_follow_up_goes_on_from_the_data_and_not_from_a_question_about_what_can_be_asked()
    {
        var conversation = SeedConversation("absensi K-002 tanggal 1 sampai 5 Desember 2026", "Siti hadir 2 hari.");
        conversation.AddUserMessage("ada pilihan chart apa aja?", Now);
        conversation.AddAssistantMessage("Pie dan bar.", DefaultModel, RoundStats, Now, answerSource: AttendanceFile.Id);
        var model = ScriptedChatModel.Replying(RoundStats, "Oke.");

        await CollectAsync(await StartAsync(model, "bikin pie", conversationId: conversation.Id));

        Assert.Equal(
            "Earlier messages:\nUser: absensi K-002 tanggal 1 sampai 5 Desember 2026\n\nLast message: bikin pie", model.Requests[0].Messages[^1].Content);
    }

    /// <summary>The user stops a slow answer and goes on: the question was completed, so nothing of it is lost.</summary>
    [Fact]
    public async Task The_completed_question_is_saved_before_the_answer_is_written()
    {
        var conversation = SeedConversation("absensi K-002 tanggal 1 sampai 5 Desember 2026", "Siti hadir 2 hari.");
        var saved = _conversations.SaveCount;
        var model = ScriptedChatModel.Rounds(
            [new ChatTextDelta("bikin pie absensi K-002 tanggal 1 sampai 5 Desember 2026"), new ChatCompleted(RoundStats)],
            [new ChatTextDelta("Siti ")]);

        await foreach (var update in (await StartAsync(model, "bikin pie", conversationId: conversation.Id)).StreamAsync(Ct))
        {
            if (update is ReplyText)
            {
                break;
            }
        }

        Assert.Equal(MessageRole.User, conversation.Messages[^1].Role);
        Assert.Equal("bikin pie absensi K-002 tanggal 1 sampai 5 Desember 2026", conversation.Messages[^1].StandaloneQuestion);
        Assert.Equal(3, _conversations.SaveCount - saved); // the message, what it is answered as, and that it was stopped
    }

    [Fact]
    public async Task A_message_answered_as_typed_is_not_kept_twice_and_not_saved_again()
    {
        var conversation = SeedConversation("absensi K-002 tanggal 1 sampai 5 Desember 2026", "Siti hadir 2 hari.");
        var saved = _conversations.SaveCount;

        await CollectAsync(await StartAsync(ScriptedChatModel.Replying(RoundStats, "Oke."), "absensi bulan ini", conversationId: conversation.Id));

        Assert.Null(conversation.Messages[^2].StandaloneQuestion);
        Assert.Equal(2, _conversations.SaveCount - saved); // the message and the answer
    }

    [Fact]
    public async Task A_wrong_answer_cannot_spread_to_later_questions_as_the_rewrite_never_sees_the_answers()
    {
        // Measured with qwen3:8b (4 of 4): one answer "... di departemen Gudang" to a question about everyone made
        // every later "bisa bikin summary jumlah karyawan bedasarkan masa kerja" count Gudang only.
        var conversation = Conversation.Start("bisa bikin summary jumlah karyawan bedasarkan masa kerja", Now);
        conversation.AddAssistantMessage(
            "Berikut adalah summary jumlah karyawan berdasarkan masa kerja di departemen Gudang: ...", DefaultModel, RoundStats, Now,
            toolCalls: [ToolCall(EmployeesFile.CountTool, ("per", "masa kerja"), ("dept", "Gudang"))],
            answerSource: EmployeesFile.Id);
        _conversations.Seed(conversation);
        var model = ScriptedChatModel.Replying(RoundStats, "Oke.");

        await CollectAsync(await StartAsync(model, "dalam bentuk pie", useAttendance: false, useEmployees: true, conversationId: conversation.Id));

        var transcript = model.Requests[0].Messages[^1].Content;
        Assert.Contains("User: bisa bikin summary jumlah karyawan bedasarkan masa kerja", transcript, StringComparison.Ordinal);
        Assert.DoesNotContain("Gudang", transcript, StringComparison.Ordinal);
    }

    // --- Follow-up questions ---

    [Fact]
    public async Task A_follow_up_is_first_rewritten_into_a_full_question_which_both_rounds_get_without_the_history()
    {
        // Measured with the history in the tool round: "bikin pie" after "K-002 tanggal 1 sampai 5 Desember" drew
        // everyone for this month, and the answer round took K-002's numbers from the earlier answer (3 of 3).
        var conversation = SeedConversation("absensi K-002 tanggal 1 sampai 5 Desember 2026", "Siti hadir 2 hari, sakit 2 hari.");
        _hr.Records.AddRange([Siti(3, AttendanceStatus.Sick), Siti(4, AttendanceStatus.Sick)]);
        var chart = new ChatToolCall(
            AttendanceTools.CountTool,
            new Dictionary<string, string> { ["karyawan"] = "K-002", ["dari"] = "2026-12-01", ["sampai"] = "2026-12-05", ["jenis"] = "pie" });
        var model = ScriptedChatModel.Rounds(
            [new ChatTextDelta("bikin pie absensi K-002 "), new ChatTextDelta("tanggal 1 sampai 5 Desember 2026"), new ChatCompleted(RoundStats)],
            [new ChatToolCallRequested(chart), new ChatCompleted(RoundStats)],
            [new ChatTextDelta("Grafik di atas menunjukkan ..."), new ChatCompleted(RoundStats)]);

        var updates = await CollectAsync(await StartAsync(model, "bikin pie", conversationId: conversation.Id));

        Assert.Equal(3, model.Requests.Count);
        var rewrite = model.Requests[0];
        Assert.Null(rewrite.Tools);
        Assert.Contains("understood without the conversation", rewrite.Messages[0].Content, StringComparison.Ordinal);
        var transcript = Assert.Single(rewrite.Messages.Skip(1)).Content;
        Assert.Contains("User: absensi K-002 tanggal 1 sampai 5 Desember 2026", transcript, StringComparison.Ordinal);
        Assert.DoesNotContain("Siti hadir", transcript, StringComparison.Ordinal);
        Assert.EndsWith("Last message: bikin pie", transcript, StringComparison.Ordinal);

        var question = new ChatTurn(ChatRole.User, "bikin pie absensi K-002 tanggal 1 sampai 5 Desember 2026");
        var choosing = model.Requests[1];
        Assert.NotNull(choosing.Tools);
        Assert.Contains("Examples:", choosing.Messages[0].Content, StringComparison.Ordinal);
        Assert.Equal(question, Assert.Single(choosing.Messages.Skip(1)));
        var answering = model.Requests[2];
        Assert.Contains("<attendance_data>", answering.Messages[0].Content, StringComparison.Ordinal);
        Assert.Equal(question, Assert.Single(answering.Messages.Skip(1)));

        // The rewrite is not shown; the user's own words are saved; its cost counts.
        Assert.Equal(["Grafik di atas menunjukkan ..."], updates.OfType<ReplyText>().Select(text => text.Text));
        Assert.Equal("bikin pie", conversation.Messages[^2].Content);
        Assert.Equal("Grafik di atas menunjukkan ...", conversation.Messages[^1].Content);
        Assert.Equal(1500, conversation.Messages[^1].Stats!.PromptTokens);
    }

    [Fact]
    public async Task A_question_about_what_can_be_asked_is_answered_from_the_help_without_a_rewrite_or_a_choice_of_tools()
    {
        // Measured: "ada pilihan chart apa aja?" after "tampilkan data absensi karyawan K-002 tanggal 1 sampai 5 desember
        // 2026" was rewritten into a request for K-002's attendance (3 of 3), and with the help text framed as
        // attendance data the answer began with attendance the model made up. Since R2b the code recognises the question.
        var conversation = SeedConversation("absensi K-002 tanggal 1 sampai 5 Desember 2026", "Siti hadir 2 hari, sakit 2 hari.");
        var model = ScriptedChatModel.Replying(RoundStats, "Pie dan bar.");

        var updates = await CollectAsync(await StartAsync(model, "ada pilihan chart apa aja?", conversationId: conversation.Id));

        var answering = Assert.Single(model.Requests);
        Assert.Null(answering.Tools);
        Assert.Contains("There is no attendance data in it", answering.Messages[0].Content, StringComparison.Ordinal);
        Assert.DoesNotContain("<attendance_data>", answering.Messages[0].Content, StringComparison.Ordinal);
        Assert.Equal(new ChatTurn(ChatRole.User, "ada pilihan chart apa aja?"), Assert.Single(answering.Messages.Skip(1)));
        Assert.Equal(AttendanceTools.HelpTool, Assert.Single(updates.OfType<ReplyToolCalled>()).ToolCall.Name);
        Assert.Equal(AttendanceTools.HelpTool, Assert.Single(conversation.Messages[^1].ToolCalls!).Name);
        Assert.Empty(_hr.Fetches);
    }

    [Theory]
    [InlineData("kamu bisa apa?")]
    [InlineData("grafik apa saja yang bisa dibuat?")]
    public async Task An_employee_help_question_is_answered_from_the_employee_help(string message)
    {
        var model = ScriptedChatModel.Replying(RoundStats, "Data karyawan.");

        var updates = await CollectAsync(await StartAsync(model, message, useAttendance: false, useEmployees: true));

        Assert.Single(model.Requests);
        Assert.Equal(EmployeesFile.HelpTool, Assert.Single(updates.OfType<ReplyToolCalled>()).ToolCall.Name);
        Assert.Equal(0, _employees.Fetches);
    }

    [Fact]
    public async Task A_question_after_only_another_answer_sources_exchanges_is_not_rewritten()
    {
        // Measured with qwen3:8b (2 of 2): "bisa bikin summary jumlah karyawan bedasarkan masa kerja" (Karyawan) after
        // "siapa aja yng tidak hadir bagian gudang bulan desember ?" (Absensi) was rewritten for Gudang only.
        var conversation = Conversation.Start("siapa aja yng tidak hadir bagian gudang bulan desember ?", Now);
        conversation.AddAssistantMessage("Rina Marlina cuti 18 Desember.", DefaultModel, RoundStats, Now, answerSource: AttendanceFile.Id);
        _conversations.Seed(conversation);
        var model = ScriptedChatModel.Replying(RoundStats, "Oke.");

        await CollectAsync(await StartAsync(model, "bisa bikin summary jumlah karyawan bedasarkan masa kerja", useAttendance: false, useEmployees: true, conversationId: conversation.Id));

        var choosing = model.Requests[0];
        Assert.NotNull(choosing.Tools);
        Assert.Equal(new ChatTurn(ChatRole.User, "bisa bikin summary jumlah karyawan bedasarkan masa kerja"), Assert.Single(choosing.Messages.Skip(1)));
    }

    [Fact]
    public async Task A_follow_up_goes_on_from_the_data_past_a_document_and_plain_chat()
    {
        var conversation = SeedConversation("absensi gudang 7 Desember 2026", "Agus hadir.");
        conversation.AddUserMessage("apa isi SOP Produksi?", Now);
        conversation.AddAssistantMessage("SOP Produksi mengatur ... [1]", DefaultModel, RoundStats, Now, answerSource: BuiltInSources.Documents);
        conversation.AddUserMessage("Halo", Now);
        conversation.AddAssistantMessage("Halo juga!", DefaultModel, RoundStats, Now, answerSource: BuiltInSources.Chat);
        var model = ScriptedChatModel.Replying(RoundStats, "Oke.");

        await CollectAsync(await StartAsync(model, "kalau tanggal 8?", conversationId: conversation.Id));

        Assert.Equal("Earlier messages:\nUser: absensi gudang 7 Desember 2026\n\nLast message: kalau tanggal 8?", model.Requests[0].Messages[^1].Content);
    }

    /// <summary>Going back to a source is a new question there: what was asked of it before the other topic is not carried along unseen.</summary>
    [Fact]
    public async Task Nothing_comes_along_from_before_a_question_to_another_source()
    {
        var conversation = SeedConversation("absensi gudang 7 Desember 2026", "Agus hadir.");
        conversation.AddUserMessage("data karyawan K-001", Now);
        conversation.AddAssistantMessage("Budi di Produksi.", DefaultModel, RoundStats, Now, answerSource: EmployeesFile.Id);
        var model = ScriptedChatModel.Replying(RoundStats, "Oke.");

        await CollectAsync(await StartAsync(model, "yang sakit bulan ini siapa?", conversationId: conversation.Id));

        Assert.Equal("yang sakit bulan ini siapa?", Assert.Single(model.Requests).Messages[^1].Content);
    }

    [Fact]
    public async Task A_question_whose_earlier_answer_failed_still_counts_as_the_same_answer_source()
    {
        // The model's round failed, so the question was saved without an answer; it is still part of this chat.
        var conversation = Conversation.Start("absensi K-002 minggu lalu", Now);
        _conversations.Seed(conversation);
        var model = ScriptedChatModel.Replying(RoundStats, "Oke.");

        await CollectAsync(await StartAsync(model, "bikin pie", conversationId: conversation.Id));

        Assert.Null(model.Requests[0].Tools);
        Assert.Contains("User: absensi K-002 minggu lalu", model.Requests[0].Messages[^1].Content, StringComparison.Ordinal);
    }

    private static MessageToolCall ToolCall(string name, params (string Name, string Value)[] arguments) =>
        new(name, arguments.ToDictionary(argument => argument.Name, argument => argument.Value), Succeeded: true, RecordCount: 1);

    [Fact]
    public async Task Without_attendance_a_follow_up_is_sent_as_written_with_the_history()
    {
        var conversation = SeedConversation("Apa itu SOP?", "SOP adalah prosedur standar.", BuiltInSources.Chat);
        var model = ScriptedChatModel.Replying(RoundStats, "Contohnya ...");

        await CollectAsync(await StartAsync(model, "Contohnya?", useAttendance: false, conversationId: conversation.Id));

        var request = Assert.Single(model.Requests);
        Assert.Equal(["Apa itu SOP?", "SOP adalah prosedur standar.", "Contohnya?"], request.Messages.Skip(1).Select(turn => turn.Content));
    }

    [Fact]
    public async Task Every_round_of_a_reply_keeps_thinking_turned_off_and_the_temperature()
    {
        // The rewrite, the round that picks tools and the round that answers: each one would think again, and
        // each one chooses words the quality tests measured at the configured temperature.
        var conversation = SeedConversation("absensi K-002 tanggal 1 Desember 2026", "Siti hadir.");
        _hr.Records.Add(Budi(1));
        var model = ScriptedChatModel.Rounds(
            [new ChatTextDelta("absensi Budi tanggal 1 Desember 2026"), new ChatCompleted(RoundStats)],
            [new ChatToolCallRequested(SearchCall(("karyawan", "Budi"), ("dari", "2026-12-01"), ("sampai", "2026-12-01"))), new ChatCompleted(RoundStats)],
            [new ChatTextDelta("Budi hadir."), new ChatCompleted(RoundStats)]);

        await CollectAsync(await StartAsync(model, "kalau Budi?", conversationId: conversation.Id, thinkingOff: true, temperature: 0.2));

        Assert.Equal([false, false, false], model.Requests.Select(request => request.Think));
        Assert.Equal([0.2, 0.2, 0.2], model.Requests.Select(request => request.Temperature));
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("TOO_LONG")]
    public async Task A_rewrite_that_is_empty_or_far_too_long_is_not_used(string rewrite)
    {
        // Longer than a question can be: the model answered or explained instead of rewriting.
        rewrite = rewrite == "TOO_LONG" ? new string('x', 501) : rewrite;
        var conversation = SeedConversation("absensi K-002 tanggal 1 Desember 2026", "Siti hadir.");
        var model = ScriptedChatModel.Rounds(
            [new ChatTextDelta(rewrite), new ChatCompleted(RoundStats)],
            [new ChatTextDelta("Oke."), new ChatCompleted(RoundStats)]);

        await CollectAsync(await StartAsync(model, "bikin pie", conversationId: conversation.Id));

        Assert.Equal("bikin pie, dari absensi K-002 tanggal 1 Desember 2026?", model.Requests[1].Messages[^1].Content);
    }

    [Theory]
    [InlineData("yang cuti tanggal 10 sampai 11 Desember 2026?", "siapa yang cuti tanggal 1 sampai 5 desember 2026?", "yang cuti tanggal 10 sampai 11 Desember 2026?")]
    [InlineData("bikin pie untuk november 2026", "bikin pie absensi K-002 bulan Desember 2026", "bikin pie untuk november 2026, dari absensi K-002?")]
    public async Task A_rewrite_that_drops_a_number_or_month_of_the_message_is_not_used(string message, string rewrite, string question)
    {
        // Measured once: the dates of the earlier question replaced the ones the user had just written.
        var conversation = SeedConversation("absensi K-002 tanggal 1 sampai 5 Desember 2026", "Siti hadir 2 hari, sakit 2 hari.");
        var model = RefusedTwice(rewrite);

        await CollectAsync(await StartAsync(model, message, conversationId: conversation.Id));

        Assert.Equal(question, model.Requests[2].Messages[^1].Content);
    }

    [Theory]
    [InlineData("bikin pie untuk november 2026", "absensi K-002 bulan November 2026", "bikin pie untuk november 2026, dari absensi K-002?")]
    public async Task A_rewrite_that_drops_the_chart_of_the_message_is_not_used(string message, string rewrite, string question)
    {
        // Measured in R2a: "bikin pie untuk november 2026" came back without "pie", and the answer was a list.
        var conversation = SeedConversation("absensi K-002 tanggal 1 sampai 5 Desember 2026", "Siti hadir 2 hari, sakit 2 hari.");
        var model = RefusedTwice(rewrite);

        await CollectAsync(await StartAsync(model, message, conversationId: conversation.Id));

        Assert.Equal(question, model.Requests[2].Messages[^1].Content);
    }

    /// <summary>
    /// The code then puts the two together. "Kalau Budi?" may replace the employee, so it only gets the period: the system cannot be
    /// asked without one.
    /// </summary>
    [Theory]
    [InlineData("bikin pie", "bikin pie absensi K-002 Desember 2026", "bikin pie, dari absensi K-002 tanggal 1 sampai 5 Desember 2026?")]
    [InlineData("bikin pie", "bikin pie absensi K-002 bulan ini", "bikin pie, dari absensi K-002 tanggal 1 sampai 5 Desember 2026?")]
    [InlineData("kalau Budi?", "absensi Budi tanggal 1 sampai 15 Desember 2026", "kalau Budi tanggal 1 sampai 5 Desember 2026?")]
    [InlineData("kalau Produksi?", "kalau Gudang?", "kalau Produksi tanggal 1 sampai 5 Desember 2026?")]
    [InlineData("diagram lingkaran dong", "absensi K-002 tanggal 1 sampai 5 Desember 2026", "diagram lingkaran dong, dari absensi K-002 tanggal 1 sampai 5 Desember 2026?")]
    public async Task A_rewrite_that_changes_the_period_or_loses_a_word_is_not_used(string message, string rewrite, string question)
    {
        // Measured in R2a: "bikin pie" after 1 to 5 December drew the whole month.
        var conversation = SeedConversation("absensi K-002 tanggal 1 sampai 5 Desember 2026", "Siti hadir 2 hari, sakit 2 hari.");
        var model = RefusedTwice(rewrite);

        await CollectAsync(await StartAsync(model, message, conversationId: conversation.Id));

        Assert.Equal(question, model.Requests[2].Messages[^1].Content);
    }

    [Theory]
    [InlineData("bikin pie", "bikin pie absensi K-002 tanggal 1 sampai 5 Desember 2026")]
    [InlineData("bikin pie", "bikin pie absensi K-002 dari 2026-12-01 sampai 2026-12-05")]
    [InlineData("kalau tanggal 8?", "absensi K-002 tanggal 8 Desember 2026")]
    [InlineData("kalau minggu lalu?", "absensi K-002 minggu lalu")]
    [InlineData("kalau besoknya?", "absensi K-002 tanggal 6 Desember 2026")]
    public async Task A_rewrite_with_the_period_of_the_earlier_question_or_of_the_message_is_used(string message, string rewrite)
    {
        var conversation = SeedConversation("absensi K-002 tanggal 1 sampai 5 Desember 2026", "Siti hadir 2 hari, sakit 2 hari.");
        var model = ScriptedChatModel.Rounds(
            [new ChatTextDelta(rewrite), new ChatCompleted(RoundStats)],
            [new ChatTextDelta("Oke."), new ChatCompleted(RoundStats)]);

        await CollectAsync(await StartAsync(model, message, conversationId: conversation.Id));

        Assert.Equal(rewrite, model.Requests[1].Messages[^1].Content);
    }

    [Fact]
    public async Task A_refused_rewrite_is_asked_for_again_and_the_model_is_told_what_it_lost()
    {
        var conversation = SeedConversation("kalau per department bulan des 2026 pie ?", "Grafik di atas menunjukkan ...");
        var model = ScriptedChatModel.Rounds(
            [new ChatTextDelta("pie absensi per departemen Desember 2026"), new ChatCompleted(RoundStats)],
            [new ChatTextDelta("pie absensi per departemen yang sakit Desember 2026"), new ChatCompleted(RoundStats)],
            [new ChatTextDelta("Oke."), new ChatCompleted(RoundStats)]);

        await CollectAsync(await StartAsync(model, "yang sakit saja", conversationId: conversation.Id));

        var again = model.Requests[1];
        Assert.Null(again.Tools);
        Assert.Contains("understood without the conversation", again.Messages[0].Content, StringComparison.Ordinal);
        Assert.Contains("it lost \"sakit\" of the last message", again.Messages[^1].Content, StringComparison.Ordinal);
        Assert.Equal("pie absensi per departemen yang sakit Desember 2026", model.Requests[2].Messages[^1].Content);
    }

    [Fact]
    public async Task The_rewrite_instructions_for_attendance_are_the_text_that_was_measured()
    {
        // Put together from the chat's frame and the toolbox's part. Since R2e the model is only told to complete the message.
        var conversation = SeedConversation("absensi K-002 Desember 2026", "Siti hadir.");
        var model = ScriptedChatModel.Rounds(
            [new ChatTextDelta("oke"), new ChatCompleted(RoundStats)],
            [new ChatTextDelta("Oke."), new ChatCompleted(RoundStats)]);

        await CollectAsync(await StartAsync(model, "oke", conversationId: conversation.Id));

        var actual = Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(model.Requests[0].Messages[0].Content)));
        Assert.True(
            actual == "7f6812891127b10b995440add388994c5430c8a4b91be8bce5c6d91dc8f731c7",
            $"The instructions that rewrite an attendance follow-up changed: their SHA-256 is now {actual}.");
    }

    [Fact]
    public async Task An_employee_follow_up_is_rewritten_with_rules_and_examples_about_employees()
    {
        // Until R2b it got the attendance rules, with "tidak hadir, sakit, cuti, terlambat" and attendance examples.
        var conversation = Conversation.Start("siapa saja karyawan Gudang?", Now);
        conversation.AddAssistantMessage("Agus dan Rina.", DefaultModel, RoundStats, Now, answerSource: EmployeesFile.Id);
        _conversations.Seed(conversation);
        var model = ScriptedChatModel.Rounds(
            [new ChatTextDelta("siapa saja karyawan Gudang yang lulusan D3?"), new ChatCompleted(RoundStats)],
            [new ChatTextDelta("Oke."), new ChatCompleted(RoundStats)]);

        await CollectAsync(await StartAsync(model, "yang lulusan D3 saja", useAttendance: false, useEmployees: true, conversationId: conversation.Id));

        var instructions = model.Requests[0].Messages[0].Content;
        Assert.StartsWith("You rewrite the user's last message in a chat about the company's employees so that", instructions, StringComparison.Ordinal);
        Assert.Contains("\n- If it is not about employees, for example thanks or a greeting, return it unchanged.\n", instructions, StringComparison.Ordinal);
        Assert.DoesNotContain("attendance", instructions, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("absensi", instructions, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("terlambat", instructions, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("karyawan", instructions[instructions.IndexOf("Examples (", StringComparison.Ordinal)..], StringComparison.Ordinal);
        Assert.Equal("siapa saja karyawan Gudang yang lulusan D3?", model.Requests[1].Messages[^1].Content);
    }

    [Theory]
    [InlineData("mksdnya per status kehadiran perdepartment yng tidak hadir", "Grafik per status kehadiran per-departemen bulan des 2026 pie ?")]
    [InlineData("yang sakit saja", "pie absensi per departemen Desember 2026")]
    [InlineData("kalau yang cuti?", "kalau yang hadir Desember 2026?")]
    public async Task A_rewrite_that_drops_a_status_of_the_message_is_not_used(string message, string rewrite)
    {
        // Measured with the user's own words: "yng tidak hadir" was dropped, and the chart tool got status="kehadiran".
        var conversation = SeedConversation("kalau per department bulan des 2026 pie ?", "Grafik di atas menunjukkan ...");
        var model = RefusedTwice(rewrite);

        await CollectAsync(await StartAsync(model, message, conversationId: conversation.Id));

        var question = model.Requests[2].Messages[^1].Content;
        Assert.StartsWith(message.TrimEnd('?'), question, StringComparison.Ordinal);
        Assert.Contains(" bulan des 2026", question, StringComparison.Ordinal);
    }

    /// <summary>
    /// Measured with qwen3:8b (2 of 2): K-002 was added to "siapa yang cuti ...", so Dewi, who was on leave, was missed. Such a
    /// question is not rewritten any more.
    /// </summary>
    [Theory]
    [InlineData("siapa yang cuti tanggal 10 sampai 11 Desember 2026?", "siapa yang cuti tanggal 10 sampai 11 Desember 2026?")]
    [InlineData("siapa yang sakit?", "siapa yang sakit tanggal 1 sampai 5 Desember 2026?")]
    [InlineData("Who was on leave on 10 December 2026?", "Who was on leave on 10 December 2026?")]
    public async Task A_question_about_who_never_gets_the_employee_of_the_earlier_one(string message, string question)
    {
        var conversation = SeedConversation("absensi K-002 tanggal 1 sampai 5 Desember 2026", "Siti hadir 2 hari, sakit 2 hari.");
        var model = ScriptedChatModel.Replying(RoundStats, "Oke.");

        await CollectAsync(await StartAsync(model, message, conversationId: conversation.Id));

        Assert.Equal(question, Assert.Single(model.Requests).Messages[^1].Content);
    }

    /// <summary>It may be about the department or about everyone, so the user is asked; an employee would not be offered.</summary>
    [Fact]
    public async Task A_question_about_who_may_still_get_a_department_and_dates()
    {
        var conversation = SeedConversation("absensi departemen Gudang 7 Desember 2026", "Agus dan Rina hadir.");
        var model = ScriptedChatModel.Replying(RoundStats, "siapa yang terlambat di departemen Gudang tanggal 7 Desember 2026?");

        await CollectAsync(await StartAsync(model, "siapa yang terlambat?", conversationId: conversation.Id));

        Assert.Equal(
            ["Siapa yang terlambat di departemen Gudang tanggal 7 Desember 2026?", "Siapa yang terlambat 7 Desember 2026, dari semua karyawan?"],
            conversation.Messages[^1].Choices!.Select(choice => choice.Question));
    }

    [Fact]
    public async Task A_rewrite_that_keeps_the_status_is_used()
    {
        var conversation = SeedConversation("kalau per department bulan des 2026 pie ?", "Grafik di atas menunjukkan ...");
        var model = ScriptedChatModel.Rounds(
            [new ChatTextDelta("pie per departemen yang Tidak Hadir bulan Desember 2026"), new ChatCompleted(RoundStats)],
            [new ChatTextDelta("Oke."), new ChatCompleted(RoundStats)]);

        await CollectAsync(await StartAsync(model, "mksdnya yng tidak hadir", conversationId: conversation.Id));

        Assert.Equal("pie per departemen yang Tidak Hadir bulan Desember 2026", model.Requests[1].Messages[^1].Content);
    }

    [Fact]
    public async Task The_rewrite_is_shown_how_to_keep_what_the_user_asks_to_count()
    {
        var conversation = SeedConversation("kalau per department bulan des 2026 pie ?", "Grafik di atas menunjukkan ...");
        var model = ScriptedChatModel.Rounds(
            [new ChatTextDelta("oke"), new ChatCompleted(RoundStats)],
            [new ChatTextDelta("Oke."), new ChatCompleted(RoundStats)]);

        await CollectAsync(await StartAsync(model, "yang sakit saja", conversationId: conversation.Id));

        Assert.Contains("\"pie absensi per departemen Maret 2025\" / \"maksudnya yang tidak hadir\" -> \"pie absensi per departemen yang tidak hadir Maret 2025\"",
            model.Requests[0].Messages[0].Content, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_rewrite_may_change_case_and_add_who_while_keeping_the_numbers_and_month()
    {
        var conversation = SeedConversation("absensi K-002 Desember 2026", "Siti hadir.");
        var model = ScriptedChatModel.Rounds(
            [new ChatTextDelta("Bikin pie absensi K-002 untuk November 2026"), new ChatCompleted(RoundStats)],
            [new ChatTextDelta("Oke."), new ChatCompleted(RoundStats)]);

        await CollectAsync(await StartAsync(model, "bikin pie untuk november 2026", conversationId: conversation.Id));

        Assert.Equal("Bikin pie absensi K-002 untuk November 2026", model.Requests[1].Messages[^1].Content);
    }

    [Theory]
    [InlineData("\"bikin pie absensi K-002 1 Desember 2026\"")]
    [InlineData("Rewritten message: bikin pie absensi K-002 1 Desember 2026")]
    [InlineData("Pertanyaan: “bikin pie absensi K-002 1 Desember 2026”\n\n(K-002 diambil dari pesan sebelumnya.)")]
    [InlineData("\n  bikin pie absensi K-002 1 Desember 2026  \n")]
    public async Task A_rewrite_is_read_without_a_label_quotes_or_notes(string rewrite)
    {
        var conversation = SeedConversation("absensi K-002 tanggal 1 Desember 2026", "Siti hadir.");
        var model = ScriptedChatModel.Rounds(
            [new ChatTextDelta(rewrite), new ChatCompleted(RoundStats)],
            [new ChatTextDelta("Oke."), new ChatCompleted(RoundStats)]);

        await CollectAsync(await StartAsync(model, "bikin pie", conversationId: conversation.Id));

        Assert.Equal("bikin pie absensi K-002 1 Desember 2026", model.Requests[1].Messages[^1].Content);
    }

    /// <summary>The model writes the same rewrite when it is asked once more, and then gets the question as the user wrote it.</summary>
    private static ScriptedChatModel RefusedTwice(string rewrite) =>
        ScriptedChatModel.Rounds(
            [new ChatTextDelta(rewrite), new ChatCompleted(RoundStats)],
            [new ChatTextDelta(rewrite), new ChatCompleted(RoundStats)],
            [new ChatTextDelta("Oke."), new ChatCompleted(RoundStats)]);

    private Conversation SeedConversation(string question, string answer, SourceId? source = null)
    {
        var conversation = Conversation.Start(question, Now);
        conversation.AddAssistantMessage(answer, DefaultModel, RoundStats, Now, answerSource: source ?? AttendanceFile.Id);
        _conversations.Seed(conversation);
        return conversation;
    }

    private static ChatToolCall SearchCall(params (string Name, string Value)[] arguments) =>
        new(AttendanceTools.DataTool, arguments.ToDictionary(argument => argument.Name, argument => argument.Value));

    private async Task<ChatTurns.ChatReply> StartAsync(
        ScriptedChatModel model,
        string message,
        bool useAttendance = true,
        Guid? conversationId = null,
        bool thinkingOff = false,
        double? temperature = null,
        bool useEmployees = false)
    {
        // Each test names its answer source, so no picker round runs before the reply.
        var source = useAttendance ? "attendance" : useEmployees ? "employees" : "chat";
        var outcome = await CreateHandler(model, thinkingOff, temperature).StartAsync(
            new SendChatMessageCommand(conversationId, message, null, Source: source), Ct);
        return outcome.Reply;
    }

    private ChatTurns CreateHandler(ScriptedChatModel model, bool thinkingOff = false, double? temperature = null) =>
        new(
            _conversations,
            model,
            new ChatActivity(),
            KnowledgeSender.Empty(),
            AttendanceTools.Create(_hr, _employees, _clock),
            EmployeesFile.Toolbox(_employees, _clock),
            new ChatOptions
            {
                DefaultModel = DefaultModel,
                AllowedModels = [DefaultModel],
                ModelsWithThinkingOff = thinkingOff ? [DefaultModel] : [],
                Temperature = temperature,
                SystemPrompt = SystemPrompt,
                ContextWindowTokens = 4096,
                ReplyTokenReserve = 1024,
                MaxMessageLength = 100,
            },
            _clock);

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
