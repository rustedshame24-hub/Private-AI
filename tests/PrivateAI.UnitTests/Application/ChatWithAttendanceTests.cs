using PrivateAI.Application.Attendance;
using PrivateAI.Application.Chat;
using PrivateAI.Application.Employees;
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
        Assert.DoesNotContain(EmployeeToolbox.EmployeesToolName, system, StringComparison.Ordinal);
    }

    [Fact]
    public async Task With_employees_only_the_employee_tools_and_how_to_use_them_are_given_to_the_model()
    {
        var model = ScriptedChatModel.Replying(RoundStats, "Halo!");

        await CollectAsync(await StartAsync(model, "Halo", useAttendance: false, useEmployees: true));

        var request = model.LastRequest!;
        Assert.Equal(
            [EmployeeToolbox.EmployeesToolName, EmployeeToolbox.ServiceYearsToolName, EmployeeToolbox.BirthdaysToolName, EmployeeToolbox.HelpToolName],
            request.Tools!.Select(tool => tool.Name));
        var system = request.Messages[0].Content;
        Assert.StartsWith(SystemPrompt, system, StringComparison.Ordinal);
        Assert.Contains(EmployeeToolbox.EmployeesToolName, system, StringComparison.Ordinal);
        Assert.DoesNotContain(AttendanceToolbox.SearchToolName, system, StringComparison.Ordinal);
    }

    [Fact]
    public async Task An_employee_question_is_answered_from_employee_data()
    {
        _hr.Employees.AddRange([Attendance.Employees.Budi, Attendance.Employees.Siti]);
        var call = new ChatToolCall(EmployeeToolbox.EmployeesToolName, new Dictionary<string, string> { ["karyawan"] = "K-002" });
        var model = ScriptedChatModel.Rounds(
            [new ChatToolCallRequested(call), new ChatCompleted(RoundStats)],
            [new ChatTextDelta("Siti Aminah, Produksi."), new ChatCompleted(RoundStats)]);

        var updates = await CollectAsync(await StartAsync(model, "data karyawan K-002", useAttendance: false, useEmployees: true));

        Assert.Equal(new EmployeeLookup("K-002", null, null), Assert.Single(_hr.EmployeeLookups));
        Assert.Empty(_hr.Lookups);
        var system = model.Requests[1].Messages[0].Content;
        Assert.Contains("<employee_data>", system, StringComparison.Ordinal);
        Assert.Contains("Siti Aminah (NIK K-002), Produksi", system, StringComparison.Ordinal);
        Assert.DoesNotContain("<attendance_data>", system, StringComparison.Ordinal);
        var used = Assert.IsType<ReplyToolCalled>(updates[0]).ToolCall;
        Assert.Equal((EmployeeToolbox.EmployeesToolName, true, 1), (used.Name, used.Succeeded, used.RecordCount));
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

        // 3072 tokens for system prompt + history: both old messages fit without tools. With tools, the rounds that
        // offer them get the question alone, so the room stays free for the tools' definitions and their results.
        Assert.Contains(withoutTools.LastRequest!.Messages, turn => turn.Content == new string('a', 3000));
        Assert.All(withTools.Requests.Where(request => request.Tools is not null), request => Assert.Equal(2, request.Messages.Count));
    }

    [Fact]
    public async Task A_follow_up_is_rewritten_from_the_last_six_earlier_messages_each_shortened()
    {
        // Measured: after a 14-record answer, the history left beside the tools' reserved room was empty, so
        // "bikin pie untuk november 2026" was never rewritten and lost K-002 (2 of 2). Who and when are in the
        // user's short questions, so long answers are cut instead of the conversation.
        var conversation = Conversation.Start("pertanyaan satu", Now);
        conversation.AddAssistantMessage("jawaban satu", DefaultModel, RoundStats, Now);
        foreach (var turn in new[] { "dua", "tiga", "empat" })
        {
            conversation.AddUserMessage($"pertanyaan {turn}", Now);
            conversation.AddAssistantMessage(turn == "empat" ? new string('b', 3000) : $"jawaban {turn}", DefaultModel, RoundStats, Now);
        }

        _conversations.Seed(conversation);
        var model = ScriptedChatModel.Replying(RoundStats, "Oke.");

        await CollectAsync(await StartAsync(model, "bikin pie", conversationId: conversation.Id));

        var transcript = model.Requests[0].Messages[^1].Content;
        Assert.DoesNotContain("satu", transcript, StringComparison.Ordinal);
        Assert.Contains("User: pertanyaan dua", transcript, StringComparison.Ordinal);
        Assert.Contains($"Assistant: {new string('b', 400)}…", transcript, StringComparison.Ordinal);
        Assert.DoesNotContain(new string('b', 401), transcript, StringComparison.Ordinal);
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
            AttendanceToolbox.ChartToolName,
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
        Assert.Contains("Assistant: Siti hadir 2 hari, sakit 2 hari.", transcript, StringComparison.Ordinal);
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
    public async Task Without_attendance_a_follow_up_is_sent_as_written_with_the_history()
    {
        var conversation = SeedConversation("Apa itu SOP?", "SOP adalah prosedur standar.");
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

        Assert.Equal("bikin pie", model.Requests[1].Messages[^1].Content);
    }

    [Theory]
    [InlineData("siapa yang cuti tanggal 10 sampai 11 Desember 2026?", "siapa yang cuti tanggal 1 sampai 5 desember 2026?")]
    [InlineData("bikin pie untuk november 2026", "bikin pie absensi K-002 bulan Desember 2026")]
    public async Task A_rewrite_that_drops_a_number_or_month_of_the_message_is_not_used(string message, string rewrite)
    {
        // Measured once: the dates of the earlier question replaced the ones the user had just written.
        var conversation = SeedConversation("absensi K-002 tanggal 1 sampai 5 Desember 2026", "Siti hadir 2 hari, sakit 2 hari.");
        var model = ScriptedChatModel.Rounds(
            [new ChatTextDelta(rewrite), new ChatCompleted(RoundStats)],
            [new ChatTextDelta("Oke."), new ChatCompleted(RoundStats)]);

        await CollectAsync(await StartAsync(model, message, conversationId: conversation.Id));

        Assert.Equal(message, model.Requests[1].Messages[^1].Content);
    }

    [Theory]
    [InlineData("mksdnya per status kehadiran perdepartment yng tidak hadir", "Grafik per status kehadiran per-departemen bulan des 2026 pie ?")]
    [InlineData("yang sakit saja", "pie absensi per departemen Desember 2026")]
    [InlineData("kalau yang cuti?", "kalau yang hadir Desember 2026?")]
    [InlineData("siapa yang terlambat?", "siapa yang hadir Desember 2026?")]
    public async Task A_rewrite_that_drops_a_status_of_the_message_is_not_used(string message, string rewrite)
    {
        // Measured with the user's own words: "yng tidak hadir" was dropped, and the chart tool got status="kehadiran".
        var conversation = SeedConversation("kalau per department bulan des 2026 pie ?", "Grafik di atas menunjukkan ...");
        var model = ScriptedChatModel.Rounds(
            [new ChatTextDelta(rewrite), new ChatCompleted(RoundStats)],
            [new ChatTextDelta("Oke."), new ChatCompleted(RoundStats)]);

        await CollectAsync(await StartAsync(model, message, conversationId: conversation.Id));

        Assert.Equal(message, model.Requests[1].Messages[^1].Content);
    }

    [Theory]
    [InlineData("siapa yang cuti tanggal 10 sampai 11 Desember 2026?", "siapa yang cuti absensi karyawan K-002 tanggal 10 sampai 11 Desember 2026?")]
    [InlineData("siapa yang sakit?", "siapa yang sakit, karyawan 0098383, Desember 2026?")]
    [InlineData("Who was on leave on 10 December 2026?", "Who was on leave, employee K-002, on 10 December 2026?")]
    public async Task A_rewrite_that_adds_an_employee_to_a_question_about_who_is_not_used(string message, string rewrite)
    {
        // Measured with qwen3:8b (2 of 2): K-002 was added to "siapa yang cuti ...", so Dewi, who was on leave, was missed.
        var conversation = SeedConversation("absensi K-002 tanggal 1 sampai 5 Desember 2026", "Siti hadir 2 hari, sakit 2 hari.");
        var model = ScriptedChatModel.Rounds(
            [new ChatTextDelta(rewrite), new ChatCompleted(RoundStats)],
            [new ChatTextDelta("Oke."), new ChatCompleted(RoundStats)]);

        await CollectAsync(await StartAsync(model, message, conversationId: conversation.Id));

        Assert.Equal(message, model.Requests[1].Messages[^1].Content);
    }

    [Fact]
    public async Task A_question_about_who_may_still_get_a_department_and_dates()
    {
        var conversation = SeedConversation("absensi departemen Gudang 7 Desember 2026", "Agus dan Rina hadir.");
        var model = ScriptedChatModel.Rounds(
            [new ChatTextDelta("siapa yang terlambat di departemen Gudang tanggal 7 Desember 2026?"), new ChatCompleted(RoundStats)],
            [new ChatTextDelta("Oke."), new ChatCompleted(RoundStats)]);

        await CollectAsync(await StartAsync(model, "siapa yang terlambat?", conversationId: conversation.Id));

        Assert.Equal("siapa yang terlambat di departemen Gudang tanggal 7 Desember 2026?", model.Requests[1].Messages[^1].Content);
    }

    [Fact]
    public async Task The_rewrite_is_told_first_that_a_question_about_who_never_gets_an_employee()
    {
        var conversation = SeedConversation("absensi K-002 Desember 2026", "Siti hadir.");
        var model = ScriptedChatModel.Rounds(
            [new ChatTextDelta("oke"), new ChatCompleted(RoundStats)],
            [new ChatTextDelta("Oke."), new ChatCompleted(RoundStats)]);

        await CollectAsync(await StartAsync(model, "oke", conversationId: conversation.Id));

        var instructions = model.Requests[0].Messages[0].Content;
        var everyone = instructions.IndexOf("never add an employee", StringComparison.Ordinal);
        var addWho = instructions.IndexOf("add who from the earlier messages", StringComparison.Ordinal);
        Assert.True(everyone >= 0 && everyone < addWho, "The rule for questions about who comes before the rule that adds who.");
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

        await CollectAsync(await StartAsync(model, "oke", conversationId: conversation.Id));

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
    [InlineData("\"bikin pie absensi K-002\"")]
    [InlineData("Rewritten message: bikin pie absensi K-002")]
    [InlineData("Pertanyaan: “bikin pie absensi K-002”\n\n(K-002 diambil dari pesan sebelumnya.)")]
    [InlineData("\n  bikin pie absensi K-002  \n")]
    public async Task A_rewrite_is_read_without_a_label_quotes_or_notes(string rewrite)
    {
        var conversation = SeedConversation("absensi K-002 tanggal 1 Desember 2026", "Siti hadir.");
        var model = ScriptedChatModel.Rounds(
            [new ChatTextDelta(rewrite), new ChatCompleted(RoundStats)],
            [new ChatTextDelta("Oke."), new ChatCompleted(RoundStats)]);

        await CollectAsync(await StartAsync(model, "bikin pie", conversationId: conversation.Id));

        Assert.Equal("bikin pie absensi K-002", model.Requests[1].Messages[^1].Content);
    }

    private Conversation SeedConversation(string question, string answer)
    {
        var conversation = Conversation.Start(question, Now);
        conversation.AddAssistantMessage(answer, DefaultModel, RoundStats, Now);
        _conversations.Seed(conversation);
        return conversation;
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

    [Theory]
    [InlineData(true, false)]
    [InlineData(false, true)]
    public async Task Employees_cannot_be_used_together_with_another_answer_source(bool useKnowledge, bool useAttendance)
    {
        // Attendance and employees are separate answer sources, so their tools never mix in one menu.
        var model = ScriptedChatModel.Replying(RoundStats, "x");

        var outcome = await CreateHandler(model).StartAsync(
            new SendChatMessageCommand(null, "Halo", null, UseKnowledge: useKnowledge, UseAttendance: useAttendance, UseEmployees: true), Ct);

        var invalid = Assert.IsType<InvalidChatInput>(outcome);
        Assert.Equal("useEmployees", invalid.Field);
        Assert.StartsWith("Choose one answer source", invalid.Error, StringComparison.Ordinal);
        Assert.Null(model.LastRequest);
        Assert.Equal(0, _conversations.SaveCount);
    }

    private static ChatToolCall SearchCall(params (string Name, string Value)[] arguments) =>
        new(AttendanceToolbox.SearchToolName, arguments.ToDictionary(argument => argument.Name, argument => argument.Value));

    private async Task<PendingReply> StartAsync(
        ScriptedChatModel model,
        string message,
        bool useAttendance = true,
        Guid? conversationId = null,
        bool thinkingOff = false,
        double? temperature = null,
        bool useEmployees = false)
    {
        var outcome = await CreateHandler(model, thinkingOff, temperature).StartAsync(
            new SendChatMessageCommand(conversationId, message, null, UseAttendance: useAttendance, UseEmployees: useEmployees), Ct);
        return Assert.IsType<ReplyStarted>(outcome).Reply;
    }

    private SendChatMessageHandler CreateHandler(ScriptedChatModel model, bool thinkingOff = false, double? temperature = null) =>
        new(
            _conversations,
            model,
            new ChatActivity(),
            new SearchKnowledgeHandler(
                new InMemoryKnowledgeDocumentRepository(), new FakeTextEmbedder(), new InMemoryKnowledgeIndex(), new KnowledgeOptions()),
            new AttendanceToolbox(_hr, new AttendanceOptions()),
            new EmployeeToolbox(_hr, new AttendanceOptions(), _clock),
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
