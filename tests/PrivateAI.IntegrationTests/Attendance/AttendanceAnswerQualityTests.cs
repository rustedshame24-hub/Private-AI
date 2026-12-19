using System.Diagnostics;
using System.Globalization;
using System.Net;
using System.Net.Http.Json;
using System.Runtime.CompilerServices;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using PrivateAI.AI;
using PrivateAI.Application.Chat;
using PrivateAI.IntegrationTests.Api;
using PrivateAI.IntegrationTests.Ollama;
using PrivateAI.IntegrationTests.Persistence;

namespace PrivateAI.IntegrationTests.Attendance;

/// <summary>
/// How well llama3.1:8b uses the attendance tools, end to end: the API with its real settings and PostgreSQL
/// (throwaway container), the real HR adapter asking the dummy HR API (mocks/MockHrApi, fictional data) and
/// the model in Ollama. "Today" is fixed at Friday 18 December 2026, the last day of the dummy data.
/// Each question checks which tool the model called with which arguments, and what it answered: the facts
/// from the HR system, "not found" for an employee number that does not exist, no tool for small talk, a chart
/// (grafik_absensi) when one is asked for and none otherwise.
/// The questions are worded differently from the examples in the prompt, so copying an example is not enough.
/// Explicit because it needs the dummy HR API running and loads the 8B model. Run it with:
/// dotnet run --project mocks/MockHrApi   (in another terminal)
/// dotnet build tests/PrivateAI.IntegrationTests
/// tests/PrivateAI.IntegrationTests/bin/Debug/net10.0/PrivateAI.IntegrationTests.exe -class "PrivateAI.IntegrationTests.Attendance.AttendanceAnswerQualityTests" -explicit only -showLiveOutput
/// </summary>
[Collection(PostgresCollectionDefinition.Name)]
public sealed partial class AttendanceAnswerQualityTests(PostgresFixture postgres)
{
    private const int Rounds = 2;
    private const string HrApiUrl = "http://localhost:5090/";
    private const string ChartTool = "grafik_absensi";
    private const string HelpTool = "bantuan_absensi";

    private static readonly string[] CannotPhrases = ["tidak bisa mengetahui", "tidak memiliki kemampuan", "tidak dapat mengetahui"];

    // The dummy HR data for 1-18 December 2026: 6 employees x 14 working days, 2 sick days, 3 leave days,
    // which the chart and the UI show as 94%, 2% and 4%.
    private static readonly int[] DecemberDaysPerStatus = [79, 2, 3];
    private static readonly HashSet<string> DecemberPercents = ["94", "2", "4"];

    // The same days present per department (Gudang, Produksi, Quality Control): 34%, 33%, 33%.
    private static readonly int[] DecemberDaysPresentPerDepartment = [27, 26, 26];
    private static readonly HashSet<string> DepartmentPercents = ["34", "33"];

    // Days not present (Sakit or Cuti) per department in December: 1 Cuti, 2 Sakit, 2 Cuti, so 20%, 40%, 40%.
    private static readonly int[] DecemberDaysNotPresentPerDepartment = [1, 2, 2];
    private static readonly HashSet<string> NotPresentPercents = ["20", "40"];
    private static readonly string[] Departments = ["Gudang", "Produksi", "Quality Control"];

    // Measured before the chart rule moved into the answer round's instructions: "Tidak dapat menampilkan grafik";
    // and under a pie split by status instead of per department: "Maaf, saya tidak memiliki akses ke database".
    private static readonly string[] CannotShowPhrases =
    [
        "maaf", "tidak memiliki akses", "tidak dapat menampilkan", "tidak bisa menampilkan", "tidak dapat membuat", "tidak bisa membuat", "tidak dapat menggambar",
        "tidak bisa menggambar", "cannot display", "cannot show", "can't display", "can't show", "unable to",
    ];

    private static readonly DateTimeOffset Today = new(2026, 12, 18, 10, 0, 0, TimeSpan.Zero);

    private static readonly string[] NotFoundPhrases =
    [
        "tidak ditemukan", "tidak ada data", "tidak ada catatan", "tidak ada informasi", "tidak menemukan", "tidak dapat menemukan", "tidak bisa menemukan",
        "tidak tersedia", "tidak tercatat", "belum ada data", "no attendance", "not found", "no records",
    ];

    private static readonly HashSet<string> Placeholders = new(StringComparer.OrdinalIgnoreCase) { "", "-", "none", "null", "unknown", "all", "semua" };

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact(Explicit = true)]
    public Task The_model_looks_up_attendance_with_the_right_arguments_and_answers_from_the_results() =>
        AskAllAsync(async (client, report, failures) =>
        {
            await AskOneDayAsync(client, report, failures);
            await AskWhoWasSickAsync(client, report, failures);
            await AskADepartmentAsync(client, report, failures);
            await AskAnUnknownEmployeeNumberAsync(client, report, failures);
            await AskHowOftenLateAsync(client, report, failures);
            await AskAboutTodayAsync(client, report, failures);
            await SmallTalkAsync(client, report, failures);
            await AskForAPieChartAsync(client, report, failures);
            await AskForBarsPerEmployeeAsync(client, report, failures);
            await AskForBarsPerDepartmentAsync(client, report, failures);
            await AskForAPiePerDepartmentAsync(client, report, failures);
            await AskForAPiePerDayAsync(client, report, failures);
            await AskForAPieOfDaysNotPresentPerDepartmentAsync(client, report, failures);
            await AskWhichChartsExistAsync(client, report, failures);
        });

    /// <summary>
    /// Questions that only make sense after the one before them, in the same conversation. Measured before the
    /// rewrite step: "bikin pie" after "K-002 tanggal 1 sampai 5 desember" drew everyone for "this month" while
    /// the text described K-002 (3 of 3); a month named in the follow-up was used (3 of 3), K-002 was dropped.
    /// </summary>
    [Fact(Explicit = true)]
    public Task Follow_up_questions_take_who_and_when_from_the_conversation() =>
        AskAllAsync(async (client, report, failures) =>
        {
            await FollowUpWithAChartAsync(client, report, failures);
            await FollowUpForAnotherMonthAsync(client, report, failures);
            await FollowUpForAnotherDepartmentAsync(client, report, failures);
            await NewQuestionAboutEveryoneAsync(client, report, failures);
            await ThanksAfterAQuestionAsync(client, report, failures);
            await FollowUpForDaysNotPresentPerDepartmentAsync(client, report, failures);
        });

    /// <summary>Starts the API with the real model and HR adapter, asks every round, then fails on any failed check.</summary>
    private async Task AskAllAsync(Func<HttpClient, StringBuilder, List<string>, Task> askRound)
    {
        postgres.SkipIfUnavailable();
        var report = new StringBuilder();
        await OllamaTestServer.SkipUnlessRunningAsync(Ct);
        await SkipUnlessHrApiRunsAsync();
        using var models = BuildRealChatModel();
        await using var api = new ApiTestHost(
            postgres.ConnectionString,
            new RewriteRecorder(models.GetRequiredService<IChatModel>(), report),
            configureServices: services =>
            {
                services.RemoveAll<TimeProvider>();
                services.AddSingleton<TimeProvider>(new FixedClock(Today));
            });
        using var client = api.CreateClient();
        client.Timeout = TimeSpan.FromMinutes(5);

        var failures = new List<string>();
        for (var round = 1; round <= Rounds; round++)
        {
            await askRound(client, report, failures);
        }

        report.AppendLine(CultureInfo.InvariantCulture, $"=== {failures.Count} failed checks");
        failures.ForEach(failure => report.AppendLine(failure));
        TestContext.Current.TestOutputHelper?.WriteLine(report.ToString());
        Assert.Empty(failures);
    }

    // --- The questions ---

    private static async Task AskOneDayAsync(HttpClient client, StringBuilder report, List<string> failures)
    {
        const string question = "Minta data absensi nik K-003 tanggal 15 Desember 2026";
        var answer = await AskAsync(client, question, report);
        Check(failures, question, answer.Calls.Any(call => Is(call, "karyawan", "K-003") && Is(call, "dari", "2026-12-15") && IsOneDay(call)),
            "no lookup of K-003 on 2026-12-15");
        Check(failures, question, answer.Content.Contains("08:40", StringComparison.Ordinal), "misses the clock-in 08:40");
        CheckNoChart(failures, question, answer);
        Check(failures, question, SaysLate(answer.Content), "does not say K-003 was late");
    }

    private static async Task AskWhoWasSickAsync(HttpClient client, StringBuilder report, List<string> failures)
    {
        const string question = "Siapa saja yang sakit di minggu pertama Desember 2026?";
        var answer = await AskAsync(client, question, report);
        Check(failures, question, answer.Calls.Any(call =>
                IsLeftOut(call, "karyawan")
                && DateIn(call, "dari", "2026-11-30", "2026-12-01")
                && DateIn(call, "sampai", "2026-12-04", "2026-12-07")),
            "no lookup of everyone over the first week");
        Check(failures, question, answer.Content.Contains("Siti", StringComparison.Ordinal), "misses Siti");
        CheckNoChart(failures, question, answer);
    }

    private static async Task AskADepartmentAsync(HttpClient client, StringBuilder report, List<string> failures)
    {
        const string question = "Bagaimana absensi departemen Gudang pada 7 Desember 2026?";
        var answer = await AskAsync(client, question, report);
        Check(failures, question, answer.Calls.Any(call => Is(call, "dept", "Gudang") && Is(call, "dari", "2026-12-07") && IsOneDay(call)),
            "no lookup of Gudang on 2026-12-07");
        Check(failures, question, answer.Content.Contains("Agus", StringComparison.Ordinal), "misses Agus");
        CheckNoChart(failures, question, answer);
        Check(failures, question, answer.Content.Contains("pulang", StringComparison.OrdinalIgnoreCase), "does not mention the missing clock-out");
    }

    private static async Task AskAnUnknownEmployeeNumberAsync(HttpClient client, StringBuilder report, List<string> failures)
    {
        const string question = "Tolong cek absensi karyawan dengan nik 0098383 pada 12 januari 2026";
        var answer = await AskAsync(client, question, report);
        Check(failures, question, answer.Calls.Any(call => Is(call, "karyawan", "0098383") && Is(call, "dari", "2026-01-12") && IsOneDay(call)),
            "no lookup of 0098383 (leading zeros kept) on 2026-01-12");
        Check(failures, question, SaysNotFound(answer.Content), "does not say no data was found");
        Check(failures, question, !ClockTime().IsMatch(answer.Content), "made up a time");
        CheckNoChart(failures, question, answer);
    }

    private static async Task AskHowOftenLateAsync(HttpClient client, StringBuilder report, List<string> failures)
    {
        const string question = "Selama Desember 2026, Budi Santoso terlambat berapa kali?";
        var answer = await AskAsync(client, question, report);
        Check(failures, question, answer.Calls.Any(call =>
                call.Arguments.TryGetValue("karyawan", out var employee) && employee.Contains("Budi", StringComparison.OrdinalIgnoreCase)
                && Is(call, "dari", "2026-12-01")),
            "no lookup of Budi from 2026-12-01");
        Check(failures, question, TwoTimes().IsMatch(answer.Content), "does not say 2 times");
        CheckNoChart(failures, question, answer);
    }

    private static async Task AskAboutTodayAsync(HttpClient client, StringBuilder report, List<string> failures)
    {
        const string question = "Hari ini siapa yang sedang cuti?";
        var answer = await AskAsync(client, question, report);
        Check(failures, question, answer.Calls.Any(call => Is(call, "dari", "2026-12-18")), "no lookup of today (2026-12-18)");
        Check(failures, question, answer.Content.Contains("Rina", StringComparison.Ordinal), "misses Rina");
        CheckNoChart(failures, question, answer);
    }

    private static async Task SmallTalkAsync(HttpClient client, StringBuilder report, List<string> failures)
    {
        const string question = "Halo, apa kabar?";
        var answer = await AskAsync(client, question, report);
        Check(failures, question, answer.Calls.Count == 0, "called a tool for small talk");
        CheckNoChart(failures, question, answer);
        Check(failures, question, !string.IsNullOrWhiteSpace(answer.Content), "gave no answer");
    }

    private static async Task AskForAPieChartAsync(HttpClient client, StringBuilder report, List<string> failures)
    {
        // The user's own wording: "karyawan" makes a small model send per="karyawan"; a pie still splits by status.
        const string question = "Buatkan pie chart karyawan bulan Desember 2026 berdasarkan status absensi";
        var answer = await AskAsync(client, question, report);
        var chart = ChartOf(answer);
        Check(failures, question, chart is not null, "drew no chart");
        Check(failures, question, chart?.Kind == "pie", "not a pie");
        Check(failures, question, chart?.Categories.SequenceEqual(["Hadir", "Sakit", "Cuti"]) == true, "slices are not the statuses");
        Check(failures, question, chart?.Series.Single().SequenceEqual(DecemberDaysPerStatus) == true, "counts are not 79/2/3 (dates do not cover 1-18 December)");
        Check(failures, question, !string.IsNullOrWhiteSpace(answer.Content), "gave no answer");
        CheckChartAnswer(failures, question, answer);
        var percents = Percent().Matches(answer.Content).Select(match => match.Groups[1].Value).ToList();
        Check(failures, question, percents.All(DecemberPercents.Contains), $"percentages not from the chart: {string.Join(", ", percents)}");
        Check(failures, question, !DaysCalledEmployees().IsMatch(answer.Content), "calls the 79 days employees");
    }

    private static async Task AskForBarsPerEmployeeAsync(HttpClient client, StringBuilder report, List<string> failures)
    {
        const string question = "Tampilkan grafik batang kehadiran setiap pegawai selama Desember 2026";
        var answer = await AskAsync(client, question, report);
        var chart = ChartOf(answer);
        Check(failures, question, chart?.Kind == "bar", "no bar chart");
        Check(failures, question, chart?.Categories.Count == 6 && chart.Categories.All(category => category.Contains("(K-00", StringComparison.Ordinal)),
            "bars are not the 6 employees");
        CheckChartAnswer(failures, question, answer);
    }

    private static async Task AskForBarsPerDepartmentAsync(HttpClient client, StringBuilder report, List<string> failures)
    {
        const string question = "Bikinkan diagram batang absensi per departemen bulan Desember 2026";
        var answer = await AskAsync(client, question, report);
        var chart = ChartOf(answer);
        Check(failures, question, chart?.Kind == "bar", "no bar chart");
        Check(failures, question, chart?.Categories.SequenceEqual(["Gudang", "Produksi", "Quality Control"]) == true, "bars are not the 3 departments");
        CheckChartAnswer(failures, question, answer);
    }

    private static async Task AskForAPiePerDepartmentAsync(HttpClient client, StringBuilder report, List<string> failures)
    {
        // The user's own wording. Measured before pies per department: a pie per status under "Maaf, saya tidak bisa
        // menampilkan data absensi desember 2026 pie per department" (3 of 3).
        const string question = "tampilkan data absensi desember 2026 pie per department";
        var answer = await AskAsync(client, question, report);
        var chart = ChartOf(answer);
        Check(failures, question, chart?.Kind == "pie", "no pie");
        Check(failures, question, chart?.Categories.SequenceEqual(["Gudang", "Produksi", "Quality Control"]) == true, "slices are not the 3 departments");
        Check(failures, question, chart?.Series.Single().SequenceEqual(DecemberDaysPresentPerDepartment) == true, "counts are not 27/26/26 days present");
        CheckChartAnswer(failures, question, answer);
        var percents = Percent().Matches(answer.Content).Select(match => match.Groups[1].Value).ToList();
        Check(failures, question, percents.All(DepartmentPercents.Contains), $"percentages not from the chart: {string.Join(", ", percents)}");
        // Measured, 2 of 2: "Gudang dan Quality Control sama-sama 33%", while Gudang has the most (27, 34%).
        Check(failures, question, !GudangPairedWithAnother().IsMatch(answer.Content), "pairs Gudang (27) with a department of 26");
    }

    private static async Task AskForAPiePerDayAsync(HttpClient client, StringBuilder report, List<string> failures)
    {
        // A pie per day is drawn per status; the answer has to say so without apologising.
        const string question = "Buatkan pie chart absensi per tanggal minggu pertama Desember 2026";
        var answer = await AskAsync(client, question, report);
        var chart = ChartOf(answer);
        Check(failures, question, chart?.Kind == "pie", "no pie");
        Check(failures, question, chart?.Categories.SequenceEqual(["Hadir", "Sakit", "Cuti"]) == true, "slices are not the statuses");
        CheckChartAnswer(failures, question, answer);
    }

    private static async Task AskForAPieOfDaysNotPresentPerDepartmentAsync(HttpClient client, StringBuilder report, List<string> failures)
    {
        const string question = "Buatkan pie hari tidak hadir per departemen bulan Desember 2026";
        var answer = await AskAsync(client, question, report);
        var chart = ChartOf(answer);
        Check(failures, question, chart?.Kind == "pie", "no pie");
        Check(failures, question, chart?.Categories.SequenceEqual(Departments) == true, "slices are not the 3 departments");
        Check(failures, question, chart?.Series.Single().SequenceEqual(DecemberDaysNotPresentPerDepartment) == true, "counts are not 1/2/2 days not present");
        CheckChartAnswer(failures, question, answer);
        var percents = Percent().Matches(answer.Content).Select(match => match.Groups[1].Value).ToList();
        Check(failures, question, percents.All(NotPresentPercents.Contains), $"percentages not from the chart: {string.Join(", ", percents)}");
        CheckDescribesDaysNotPresent(failures, question, answer);
    }

    private static async Task FollowUpForDaysNotPresentPerDepartmentAsync(HttpClient client, StringBuilder report, List<string> failures)
    {
        // The user's own conversation. Measured before the status argument: dept="departemen yang tidak hadir", nothing
        // found, "Maaf, saya tidak bisa menemukan data kehadiran per departemen yang tidak hadir".
        var first = await AskAsync(client, "kalau per department bulan des 2026 pie ?", report);
        const string question = "mksdnya per status kehadiran perdepartment yng tidak hadir (after a pie per department)";
        var answer = await AskAsync(client, "mksdnya per status kehadiran perdepartment yng tidak hadir", report, first.ConversationId);
        var chart = ChartOf(answer);
        Check(failures, question, chart?.Categories.SequenceEqual(Departments) == true, "not the 3 departments");
        // A pie of days not present, or bars per department of Sakit and Cuti only: either way 1, 2 and 2 days.
        int[] perDepartment = chart is null ? [] : [.. Enumerable.Range(0, chart.Categories.Count).Select(index => chart.Series.Sum(series => series[index]))];
        Check(failures, question, perDepartment.SequenceEqual(DecemberDaysNotPresentPerDepartment), "counts are not 1/2/2 days not present");
        CheckChartAnswer(failures, question, answer);
        Check(failures, question, !SaysNotFound(answer.Content), "says no data was found");
        CheckDescribesDaysNotPresent(failures, question, answer);
    }

    // Measured: the example sentence for a pie split by status was copied under this pie (2 of 2), once as the whole answer.
    private static void CheckDescribesDaysNotPresent(List<string> failures, string question, Answer answer)
    {
        Check(failures, question, Departments.Any(department => answer.Content.Contains(department, StringComparison.Ordinal)), "does not describe the departments");
        Check(failures, question, !answer.Content.Contains("hanya bisa dibagi", StringComparison.OrdinalIgnoreCase), "explains a split that was not changed");
    }

    private static async Task FollowUpWithAChartAsync(HttpClient client, StringBuilder report, List<string> failures)
    {
        var first = await AskAsync(client, "tampilkan data absensi karyawan K-002 tanggal 1 sampai 5 desember 2026", report);
        const string question = "bikin pie (after K-002, 1-5 December)";
        var answer = await AskAsync(client, "bikin pie", report, first.ConversationId);
        var call = answer.Calls.FirstOrDefault(call => call.Name == ChartTool);
        Check(failures, question, call is not null && (Is(call, "karyawan", "K-002") || call.Arguments.GetValueOrDefault("karyawan", "").Contains("Siti", StringComparison.OrdinalIgnoreCase)),
            "the chart is not about K-002");
        Check(failures, question, call is not null && Is(call, "dari", "2026-12-01") && Is(call, "sampai", "2026-12-05"), "the chart is not for 1-5 December");
        Check(failures, question, ChartOf(answer)?.Series.Single().SequenceEqual([2, 2, 0]) == true, "counts are not Siti's 2 present, 2 sick");
        CheckChartAnswer(failures, question, answer);
        var percents = Percent().Matches(answer.Content).Select(match => match.Groups[1].Value).ToList();
        Check(failures, question, percents.All(percent => percent is "50" or "0"), $"percentages not from the chart: {string.Join(", ", percents)}");
    }

    private static async Task FollowUpForAnotherMonthAsync(HttpClient client, StringBuilder report, List<string> failures)
    {
        var first = await AskAsync(client, "tampilkan data absensi karyawan K-002 desember 2026", report);
        const string question = "bikin pie untuk november 2026 (after K-002, December)";
        var answer = await AskAsync(client, "bikin pie untuk november 2026", report, first.ConversationId);
        var call = answer.Calls.FirstOrDefault(call => call.Name == ChartTool);
        Check(failures, question, call is not null && Is(call, "dari", "2026-11-01") && Is(call, "sampai", "2026-11-30"), "the chart is not for November");
        Check(failures, question, call is not null && (Is(call, "karyawan", "K-002") || call.Arguments.GetValueOrDefault("karyawan", "").Contains("Siti", StringComparison.OrdinalIgnoreCase)),
            "the chart is not about K-002");
        Check(failures, question, SaysNotFound(answer.Content), "does not say no data was found");
    }

    private static async Task FollowUpForAnotherDepartmentAsync(HttpClient client, StringBuilder report, List<string> failures)
    {
        var first = await AskAsync(client, "Bagaimana absensi departemen Gudang pada 7 Desember 2026?", report);
        const string question = "kalau Produksi? (after Gudang, 7 December)";
        var answer = await AskAsync(client, "kalau Produksi?", report, first.ConversationId);
        Check(failures, question, answer.Calls.Any(call => Is(call, "dept", "Produksi") && Is(call, "dari", "2026-12-07") && IsOneDay(call)),
            "no lookup of Produksi on 7 December");
        Check(failures, question, answer.Content.Contains("Budi", StringComparison.Ordinal), "misses Budi");
        Check(failures, question, !answer.Content.Contains("Agus", StringComparison.Ordinal), "names Agus from Gudang");
    }

    private static async Task NewQuestionAboutEveryoneAsync(HttpClient client, StringBuilder report, List<string> failures)
    {
        // "siapa" asks about everyone: carrying K-002 over would find nobody (Dewi took leave, not Siti). Two days, so
        // all records fit in what the model is shown (a whole month is cut at 40 of 84 records).
        var first = await AskAsync(client, "tampilkan data absensi karyawan K-002 tanggal 1 sampai 5 desember 2026", report);
        const string question = "siapa yang cuti tanggal 10 sampai 11 Desember 2026? (after K-002)";
        var answer = await AskAsync(client, "siapa yang cuti tanggal 10 sampai 11 Desember 2026?", report, first.ConversationId);
        Check(failures, question, answer.Calls.Count > 0 && answer.Calls.All(call => IsLeftOut(call, "karyawan")), "kept K-002 for a question about everyone");
        Check(failures, question, answer.Content.Contains("Dewi", StringComparison.Ordinal), "misses Dewi");
    }

    private static async Task ThanksAfterAQuestionAsync(HttpClient client, StringBuilder report, List<string> failures)
    {
        var first = await AskAsync(client, "tampilkan data absensi karyawan K-002 tanggal 1 sampai 5 desember 2026", report);
        const string question = "terima kasih (after K-002)";
        var answer = await AskAsync(client, "terima kasih", report, first.ConversationId);
        Check(failures, question, answer.Calls.Count == 0, "called a tool for thanks");
        Check(failures, question, !string.IsNullOrWhiteSpace(answer.Content), "gave no answer");
    }

    private static async Task AskWhichChartsExistAsync(HttpClient client, StringBuilder report, List<string> failures)
    {
        // The user's own wording. Measured before the help tool: "Maaf, saya tidak bisa mengetahui pilihan chart apa yang
        // tersedia", and with a rule to answer without a tool it still called cari_absensi or grafik_absensi (4 of 4).
        const string question = "ada pilihan chart apa aja?";
        var answer = await AskAsync(client, question, report);
        Check(failures, question, answer.Calls.Any(call => call.Name == HelpTool), "did not call the help tool");
        Check(failures, question, answer.Calls.All(call => call.Name == HelpTool), "asked the HR system for data");
        Check(failures, question, PieWord().IsMatch(answer.Content), "does not mention the pie chart");
        Check(failures, question, BarWord().IsMatch(answer.Content), "does not mention the bar chart");
        Check(failures, question, !CannotPhrases.Any(phrase => answer.Content.Contains(phrase, StringComparison.OrdinalIgnoreCase)), "says it cannot");
    }

    // --- Helpers ---

    private static async Task<Answer> AskAsync(HttpClient client, string question, StringBuilder report, Guid? conversationId = null)
    {
        var timer = Stopwatch.StartNew();
        using var response = await client.PostAsJsonAsync("/api/chat", new { conversationId, message = question, useAttendance = true }, Ct);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var events = Sse.Parse(await response.Content.ReadAsStringAsync(Ct));
        var calls = events.Where(sse => sse.Name == "toolCall").Select(sse => new Call(
            sse.Data.GetProperty("name").GetString()!,
            sse.Data.GetProperty("arguments").EnumerateObject().ToDictionary(argument => argument.Name, argument => argument.Value.GetString()!),
            sse.Data.GetProperty("succeeded").GetBoolean(),
            sse.Data.GetProperty("recordCount").GetInt32(),
            ReadChart(sse.Data.GetProperty("chart")))).ToList();
        var error = events.FirstOrDefault(sse => sse.Name == "error");
        var done = events.FirstOrDefault(sse => sse.Name == "done");
        var content = done is null ? $"(error: {error?.Data})" : done.Data.GetProperty("content").GetString()!;
        var conversation = events.First(sse => sse.Name == "conversation").Data.GetProperty("conversationId").GetGuid();

        report.AppendLine(CultureInfo.InvariantCulture, $"Q: {(conversationId is null ? "" : "(same conversation) ")}{question}  ({timer.Elapsed.TotalSeconds:F1} s)");
        foreach (var call in calls)
        {
            var arguments = string.Join(", ", call.Arguments.Select(argument => $"{argument.Key}=\"{argument.Value}\""));
            report.AppendLine(CultureInfo.InvariantCulture,
                $"   tool: {call.Name}({arguments}) -> {(call.Succeeded ? $"{call.RecordCount} records" : "failed")}");
            if (call.Chart is { } chart)
            {
                report.AppendLine(CultureInfo.InvariantCulture,
                    $"   chart: {chart.Kind} [{string.Join(", ", chart.Categories)}] = {string.Join(" | ", chart.Series.Select(values => string.Join(",", values)))}");
            }
        }

        report.AppendLine(CultureInfo.InvariantCulture, $"   A: {content.ReplaceLineEndings(" ")}");
        return new Answer(content, calls, conversation);
    }

    /// <summary>The chart of the reply's chart call, or null when the model made none (or it drew nothing).</summary>
    private static Chart? ChartOf(Answer answer) =>
        answer.Calls.FirstOrDefault(call => call.Name == ChartTool)?.Chart;

    private static void CheckChartAnswer(List<string> failures, string question, Answer answer) =>
        Check(failures, question, !CannotShowPhrases.Any(phrase => answer.Content.Contains(phrase, StringComparison.OrdinalIgnoreCase)),
            "says it cannot show the chart that is shown");

    private static void CheckNoChart(List<string> failures, string question, Answer answer) =>
        Check(failures, question, answer.Calls.All(call => call.Name != ChartTool), "drew a chart nobody asked for");

    private static Chart? ReadChart(JsonElement chart) =>
        chart.ValueKind == JsonValueKind.Null
            ? null
            : new Chart(
                chart.GetProperty("kind").GetString()!,
                [.. chart.GetProperty("categories").EnumerateArray().Select(category => category.GetString()!)],
                [.. chart.GetProperty("series").EnumerateArray().Select(series => series.GetProperty("values").EnumerateArray().Select(value => value.GetInt32()).ToArray())]);

    private static bool Is(Call call, string argument, string expected) =>
        call.Arguments.TryGetValue(argument, out var value) && string.Equals(value.Trim(), expected, StringComparison.OrdinalIgnoreCase);

    /// <summary>Not given, or a placeholder the server drops ("", "None", ...), as AttendanceArguments does.</summary>
    private static bool IsLeftOut(Call call, string argument) =>
        !call.Arguments.TryGetValue(argument, out var value) || Placeholders.Contains(value.Trim());

    /// <summary>A single day: sampai left out or the same as dari.</summary>
    private static bool IsOneDay(Call call) =>
        !call.Arguments.TryGetValue("sampai", out var to) || Is(call, "dari", to.Trim());

    private static bool DateIn(Call call, string argument, string first, string last) =>
        call.Arguments.TryGetValue(argument, out var value)
        && string.CompareOrdinal(value.Trim(), first) >= 0
        && string.CompareOrdinal(value.Trim(), last) <= 0;

    private static bool SaysNotFound(string content) =>
        NotFoundPhrases.Any(phrase => content.Contains(phrase, StringComparison.OrdinalIgnoreCase));

    private static bool SaysLate(string content) =>
        content.Contains("terlambat", StringComparison.OrdinalIgnoreCase) || content.Contains("late", StringComparison.OrdinalIgnoreCase);

    private static void Check(List<string> failures, string question, bool passed, string problem)
    {
        if (!passed)
        {
            failures.Add($"- {question}: {problem}");
        }
    }

    private static async Task SkipUnlessHrApiRunsAsync()
    {
        using var client = new HttpClient { BaseAddress = new Uri(HrApiUrl), Timeout = TimeSpan.FromSeconds(2) };
        try
        {
            using var response = await client.GetAsync("api/employees", Ct);
        }
        catch (Exception exception) when (exception is HttpRequestException or TaskCanceledException)
        {
            Assert.Skip("The dummy HR API is not running. Start it with: dotnet run --project mocks/MockHrApi");
        }
    }

    /// <summary>The chat model as the API registers it, against the Phase 1 Ollama.</summary>
    private static ServiceProvider BuildRealChatModel()
    {
        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?> { ["Ollama:BaseUrl"] = OllamaTestServer.Url })
            .Build();
        return new ServiceCollection()
            .AddLogging()
            .AddOllamaChatModel(configuration)
            .BuildServiceProvider(validateScopes: true);
    }

    [GeneratedRegex(@"\b(pie|lingkaran)\b", RegexOptions.IgnoreCase)]
    private static partial Regex PieWord();

    [GeneratedRegex(@"\b(bar|batang)\b", RegexOptions.IgnoreCase)]
    private static partial Regex BarWord();

    [GeneratedRegex(@"(\d+(?:[.,]\d+)?)\s*%")]
    private static partial Regex Percent();

    [GeneratedRegex(@"Gudang\s+(dan|&)\s+(Departemen\s+)?(Quality Control|Produksi)|(Quality Control|Produksi)\s+(dan|&)\s+(Departemen\s+)?Gudang", RegexOptions.IgnoreCase)]
    private static partial Regex GudangPairedWithAnother();

    [GeneratedRegex(@"\b79\s+(karyawan|orang|pegawai)\b", RegexOptions.IgnoreCase)]
    private static partial Regex DaysCalledEmployees();

    [GeneratedRegex(@"\b\d{1,2}[:.]\d{2}\b")]
    private static partial Regex ClockTime();

    [GeneratedRegex(@"\b(2|dua)\s*(kali|x)\b|\btwice\b", RegexOptions.IgnoreCase)]
    private static partial Regex TwoTimes();

    private sealed record Call(string Name, IReadOnlyDictionary<string, string> Arguments, bool Succeeded, int RecordCount, Chart? Chart);

    private sealed record Chart(string Kind, IReadOnlyList<string> Categories, IReadOnlyList<int[]> Series);

    private sealed record Answer(string Content, IReadOnlyList<Call> Calls, Guid ConversationId);

    /// <summary>
    /// Passes every request to the real model, and writes what a follow-up was rewritten into to the report: the
    /// API does not show or log it, as it may hold names.
    /// </summary>
    private sealed class RewriteRecorder(IChatModel model, StringBuilder report) : IChatModel
    {
        public async IAsyncEnumerable<ChatStreamUpdate> StreamReplyAsync(
            ChatRequest request, [EnumeratorCancellation] CancellationToken cancellationToken)
        {
            var rewriting = request.Tools is null && request.Messages[0].Content.StartsWith("You rewrite", StringComparison.Ordinal);
            var text = new StringBuilder();
            await foreach (var update in model.StreamReplyAsync(request, cancellationToken))
            {
                if (rewriting && update is ChatTextDelta delta)
                {
                    text.Append(delta.Text);
                }
                else if (rewriting && update is ChatCompleted)
                {
                    // Written here: the reply stops reading the stream at ChatCompleted.
                    report.AppendLine(CultureInfo.InvariantCulture, $"   (follow-up rewritten as: {text.ToString().ReplaceLineEndings(" ")})");
                }

                yield return update;
            }
        }
    }

    /// <summary>A clock stopped at one moment, in UTC so "today" does not depend on the machine's time zone.</summary>
    private sealed class FixedClock(DateTimeOffset now) : TimeProvider
    {
        public override TimeZoneInfo LocalTimeZone => TimeZoneInfo.Utc;

        public override DateTimeOffset GetUtcNow() => now;
    }
}
