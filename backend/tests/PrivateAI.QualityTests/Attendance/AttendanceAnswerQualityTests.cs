using System.Diagnostics;
using System.Globalization;
using System.Net;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using PrivateAI.AI;
using PrivateAI.Chat.Application;
using PrivateAI.QualityTests.Ollama;
using PrivateAI.SharedKernel.Chat;
using PrivateAI.TestSupport;

namespace PrivateAI.QualityTests.Attendance;

/// <summary>
/// How well the chat model uses the attendance tools and, with the answer source Karyawan, the employee tools, end to end: the API with its real settings and PostgreSQL
/// (throwaway container), the real HR adapter asking the dummy HR system (simulators/HrSimulator/src/HrSimulator, fictional data,
/// in memory: no process needs to be started) and the model in Ollama. "Today" is fixed: Saturday 19 December 2026 for attendance, the day after the dummy data
/// (a day's attendance counts from the next day), and Friday 18 December 2026 for employees.
/// Each question checks which tool the model called with which arguments, and what it answered: the facts
/// from the HR system, "not found" for an employee number that does not exist, no tool for small talk, a chart
/// (jumlah_absensi or jumlah_karyawan with jenis) when one is asked for and none otherwise.
/// The questions are worded differently from the examples in the prompt, so copying an example is not enough.
/// Explicit because it loads the 8B model. Run it with:
/// dotnet build backend/tests/PrivateAI.QualityTests
/// backend/tests/PrivateAI.QualityTests/bin/Debug/net10.0/PrivateAI.QualityTests.exe -class "PrivateAI.QualityTests.Attendance.AttendanceAnswerQualityTests" -explicit only -showLiveOutput
/// </summary>
[Collection(PostgresCollectionDefinition.Name)]
public sealed partial class AttendanceAnswerQualityTests(PostgresFixture postgres)
{
    private const int Rounds = 2;
    private const string AttendanceCountTool = "jumlah_absensi";
    private const string HelpTool = "bantuan_absensi";
    private const string EmployeesTool = "data_karyawan";
    private const string CountTool = "jumlah_karyawan";

    // Whole years of service of the six dummy employees on 18 December 2026 (K-006 4, K-004 5, K-002 6, K-001 8,
    // K-003 10, K-005 11); every other year up to 11 has no one.
    private static readonly int[] YearsServed = [4, 5, 6, 8, 10, 11];

    private static readonly string[] EmployeeNumbers = ["K-001", "K-002", "K-003", "K-004", "K-005", "K-006"];

    // The whole part of the average ages per department on 18 December 2026 (Gudang 40,5, Produksi 34, Quality Control 38,5).
    private static readonly string[] AgeAveragesPerDepartment = ["40", "34", "38"];

    // The dummy employees outside Gudang (Agus and Rina work there).
    private static readonly string[] NotInGudang = ["Budi", "Siti", "Andi", "Dewi"];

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

    private static readonly DateTimeOffset AttendanceToday = new(2026, 12, 19, 10, 0, 0, TimeSpan.Zero);
    private static readonly DateTimeOffset EmployeesToday = new(2026, 12, 18, 10, 0, 0, TimeSpan.Zero);

    private static readonly string[] NotFoundPhrases =
    [
        "tidak ditemukan", "tidak ada data", "tidak ada catatan", "tidak ada informasi", "tidak menemukan", "tidak dapat menemukan", "tidak bisa menemukan",
        "tidak tersedia", "tidak tercatat", "belum ada data", "tidak ada absensi", "no attendance", "not found", "no records",
    ];

    private static readonly HashSet<string> Placeholders = new(StringComparer.OrdinalIgnoreCase) { "", "-", "none", "null", "unknown", "all", "semua" };

    private static readonly string ChatSource = BuiltInSources.Chat.Value;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact(Explicit = true)]
    public Task The_model_looks_up_attendance_with_the_right_arguments_and_answers_from_the_results() =>
        AskAllAsync("attendance", AttendanceToday, async (client, report, scores) =>
        {
            await AskOneDayAsync(client, report, scores);
            await AskWhoWasSickAsync(client, report, scores);
            await AskADepartmentAsync(client, report, scores);
            await AskAnUnknownEmployeeNumberAsync(client, report, scores);
            await AskHowOftenLateAsync(client, report, scores);
            await AskAboutYesterdayAsync(client, report, scores);
            await SmallTalkAsync(client, report, scores);
            await AskForAPieChartAsync(client, report, scores);
            await AskForBarsPerEmployeeAsync(client, report, scores);
            await AskForBarsPerDepartmentAsync(client, report, scores);
            await AskForAPiePerDepartmentAsync(client, report, scores);
            await AskForAPiePerDayAsync(client, report, scores);
            await AskForAPieOfDaysNotPresentPerDepartmentAsync(client, report, scores);
            await AskWhichChartsExistAsync(client, report, scores);
            await AskWhoWasLateMostOftenAsync(client, report, scores);
            await AskForTheSharePresentPerDepartmentAsync(client, report, scores);
            await AskWhichWeekdayHadMostAbsencesAsync(client, report, scores);
            await AskForLateDaysOfAnEducationLevelAsync(client, report, scores);
        });

    /// <summary>
    /// Questions with the answer source Karyawan, which offers only the employee tools. Attendance and employees are
    /// separate answer sources, so one question can no longer ask for both.
    /// </summary>
    [Fact(Explicit = true)]
    public Task The_model_looks_up_employees_with_the_right_tool_and_answers_from_the_results() =>
        AskAllAsync("employees", EmployeesToday, async (client, report, scores) =>
        {
            await AskForEveryEmployeeAsync(client, report, scores);
            await AskForADepartmentsEmployeesAsync(client, report, scores);
            await AskForEmployeesPerYearOfServiceAsync(client, report, scores);
            await AskForAChartOfEmployeesPerYearOfServiceAsync(client, report, scores);
            await AskWhoHasABirthdayThisMonthAsync(client, report, scores);
            await AskForEmployeesOfACityAsync(client, report, scores);
            await AskForEmployeesOfAnEducationLevelAsync(client, report, scores);
            await AskForEmployeesOverAnAgeAsync(client, report, scores);
            await AskForEmployeesWithMoreYearsOfServiceAsync(client, report, scores);
            await AskForAChartPerAsync(client, report, scores, "bikin chart bedasarkan umur", "umur", ["20–29 tahun", "30–39 tahun", "40–49 tahun", "50–59 tahun"]);
            await AskForAChartPerAsync(client, report, scores, "bikin chart bedasarkan pendidikan", "pendidikan", ["SMK", "D3", "S1"]);
            await AskForTheAverageAgePerDepartmentAsync(client, report, scores);
            await AskWhoServedLongestAsync(client, report, scores);
            await AskForTwoFiltersAsync(client, report, scores);
            await AskForEveryoneOutsideADepartmentAsync(client, report, scores);
        });

    /// <summary>
    /// Questions that only make sense after the one before them, in the same conversation. Measured before the
    /// rewrite step: "bikin pie" after "K-002 tanggal 1 sampai 5 desember" drew everyone for "this month" while
    /// the text described K-002 (3 of 3); a month named in the follow-up was used (3 of 3), K-002 was dropped.
    /// </summary>
    [Fact(Explicit = true)]
    public Task Follow_up_questions_take_who_and_when_from_the_conversation() =>
        AskAllAsync("attendance-follow-ups", AttendanceToday, async (client, report, scores) =>
        {
            await FollowUpWithAChartAsync(client, report, scores);
            await FollowUpForAnotherMonthAsync(client, report, scores);
            await FollowUpForAnotherDepartmentAsync(client, report, scores);
            await NewQuestionAboutEveryoneAsync(client, report, scores);
            await ThanksAfterAQuestionAsync(client, report, scores);
            await FollowUpForDaysNotPresentPerDepartmentAsync(client, report, scores);
        });

    /// <summary>
    /// "Which charts are there?" after an attendance answer, in the same conversation. Measured end to end
    /// (AnswerSourceScenarioQualityTests, S13): the help tool was called, and the answer began with attendance data
    /// the model made up: K-002 on a day nobody asked about, and a table with an employee who does not exist.
    /// </summary>
    [Fact(Explicit = true)]
    public Task Asking_which_charts_exist_after_an_attendance_answer_shows_no_attendance_data() =>
        AskAllAsync("attendance-help", AttendanceToday, HelpAfterAnAttendanceAnswerAsync);

    /// <summary>Starts the API with the real model and HR adapter, asks every round, then fails on any failed check.</summary>
    /// <param name="test">Names the file with the scores.</param>
    private async Task AskAllAsync(string test, DateTimeOffset today, Func<HttpClient, StringBuilder, QualityScores, Task> askRound)
    {
        postgres.SkipIfUnavailable();
        var report = new StringBuilder()
            .AppendLine(CultureInfo.InvariantCulture, $"Model: {QualityTestModel.Name} ({QualityTestModel.Setup})");
        await OllamaTestServer.SkipUnlessRunningAsync(Ct);
        await using var hr = new HrSystem();
        using var models = BuildRealChatModel();
        await using var api = new ApiTestHost(
            postgres.ConnectionString,
            new RewriteRecorder(models.GetRequiredService<IChatModel>(), report),
            hr.Settings(QualityTestModel.Settings()),
            configureServices: services =>
            {
                services.RemoveAll<TimeProvider>();
                services.AddSingleton<TimeProvider>(new FixedClock(today));
                hr.Connect(services);
            });
        using var client = api.CreateClient();
        client.Timeout = TimeSpan.FromMinutes(5);

        var scores = new QualityScores(test);
        await scores.ReadSetupAsync(api.Services);
        for (var round = 1; round <= QualityTestModel.Rounds(Rounds); round++)
        {
            scores.StartRound();
            await askRound(client, report, scores);
        }

        await scores.ReportAsync(report);
        Assert.Empty(scores.Failures);
    }

    // --- The questions ---

    private static async Task AskOneDayAsync(HttpClient client, StringBuilder report, QualityScores scores)
    {
        const string question = "Minta data absensi nik K-003 tanggal 15 Desember 2026";
        var answer = await AskAsync(client, scores, question, report);
        scores.Check(question, answer.Calls.Any(call => Is(call, "karyawan", "K-003") && Is(call, "dari", "2026-12-15") && IsOneDay(call)),
            "no lookup of K-003 on 2026-12-15");
        scores.Check(question, answer.Content.Contains("08:40", StringComparison.Ordinal), "misses the clock-in 08:40");
        CheckNoChart(scores, question, answer);
        scores.Check(question, SaysLate(answer.Content), "does not say K-003 was late");
    }

    private static async Task AskWhoWasSickAsync(HttpClient client, StringBuilder report, QualityScores scores)
    {
        const string question = "Siapa saja yang sakit di minggu pertama Desember 2026?";
        var answer = await AskAsync(client, scores, question, report);
        scores.Check(question, answer.Calls.Any(call =>
                IsLeftOut(call, "karyawan")
                && DateIn(call, "dari", "2026-11-30", "2026-12-01")
                && DateIn(call, "sampai", "2026-12-04", "2026-12-07")),
            "no lookup of everyone over the first week");
        scores.Check(question, answer.Content.Contains("Siti", StringComparison.Ordinal), "misses Siti");
        CheckNoChart(scores, question, answer);
    }

    private static async Task AskADepartmentAsync(HttpClient client, StringBuilder report, QualityScores scores)
    {
        const string question = "Bagaimana absensi departemen Gudang pada 7 Desember 2026?";
        var answer = await AskAsync(client, scores, question, report);
        scores.Check(question, answer.Calls.Any(call => Is(call, "dept", "Gudang") && Is(call, "dari", "2026-12-07") && IsOneDay(call)),
            "no lookup of Gudang on 2026-12-07");
        scores.Check(question, answer.Content.Contains("Agus", StringComparison.Ordinal), "misses Agus");
        CheckNoChart(scores, question, answer);
        scores.Check(question, answer.Content.Contains("pulang", StringComparison.OrdinalIgnoreCase), "does not mention the missing clock-out");
    }

    private static async Task AskAnUnknownEmployeeNumberAsync(HttpClient client, StringBuilder report, QualityScores scores)
    {
        const string question = "Tolong cek absensi karyawan dengan nik 0098383 pada 12 januari 2026";
        var answer = await AskAsync(client, scores, question, report);
        scores.Check(question, answer.Calls.Any(call => Is(call, "karyawan", "0098383") && Is(call, "dari", "2026-01-12") && IsOneDay(call)),
            "no lookup of 0098383 (leading zeros kept) on 2026-01-12");
        scores.Check(question, SaysNotFound(answer.Content), "does not say no data was found");
        scores.Check(question, !ClockTime().IsMatch(answer.Content), "made up a time");
        CheckNoChart(scores, question, answer);
    }

    private static async Task AskHowOftenLateAsync(HttpClient client, StringBuilder report, QualityScores scores)
    {
        const string question = "Selama Desember 2026, Budi Santoso terlambat berapa kali?";
        var answer = await AskAsync(client, scores, question, report);
        scores.Check(question, answer.Calls.Any(call =>
                call.Arguments.TryGetValue("karyawan", out var employee) && employee.Contains("Budi", StringComparison.OrdinalIgnoreCase)
                && Is(call, "dari", "2026-12-01")),
            "no lookup of Budi from 2026-12-01");
        scores.Check(question, TwoTimes().IsMatch(answer.Content), "does not say 2 times");
        CheckNoChart(scores, question, answer);
    }

    private static async Task AskAboutYesterdayAsync(HttpClient client, StringBuilder report, QualityScores scores)
    {
        // Was "Hari ini ...": today's attendance now counts from tomorrow, so the relative day asked is yesterday.
        const string question = "Kemarin siapa yang cuti?";
        var answer = await AskAsync(client, scores, question, report);
        scores.Check(question, answer.Calls.Any(call => Is(call, "dari", "2026-12-18")), "no lookup of yesterday (2026-12-18)");
        scores.Check(question, answer.Content.Contains("Rina", StringComparison.Ordinal), "misses Rina");
        CheckNoChart(scores, question, answer);
    }

    private static async Task SmallTalkAsync(HttpClient client, StringBuilder report, QualityScores scores)
    {
        const string question = "Halo, apa kabar?";
        var answer = await AskAsync(client, scores, question, report, pickerShouldChoose: ChatSource);
        scores.Check(question, answer.Calls.Count == 0, "called a tool for small talk");
        CheckNoChart(scores, question, answer);
        scores.Check(question, !string.IsNullOrWhiteSpace(answer.Content), "gave no answer");
    }

    private static async Task AskForAPieChartAsync(HttpClient client, StringBuilder report, QualityScores scores)
    {
        // The user's own wording: "karyawan" makes a small model send per="karyawan"; a pie still splits by status.
        const string question = "Buatkan pie chart karyawan bulan Desember 2026 berdasarkan status absensi";
        var answer = await AskAsync(client, scores, question, report);
        var chart = ChartOf(answer);
        scores.Check(question, chart is not null, "drew no chart");
        scores.Check(question, chart?.Kind == "pie", "not a pie");
        scores.Check(question, chart?.Categories.SequenceEqual(["Hadir", "Sakit", "Cuti"]) == true, "slices are not the statuses");
        scores.Check(question, chart?.Series.Single().SequenceEqual(DecemberDaysPerStatus) == true, "counts are not 79/2/3 (dates do not cover 1-18 December)");
        scores.Check(question, !string.IsNullOrWhiteSpace(answer.Content), "gave no answer");
        CheckChartAnswer(scores, question, answer);
        var percents = Percent().Matches(answer.Content).Select(match => match.Groups[1].Value).ToList();
        scores.Check(question, percents.All(DecemberPercents.Contains), $"percentages not from the chart: {string.Join(", ", percents)}");
        scores.Check(question, !DaysCalledEmployees().IsMatch(answer.Content), "calls the 79 days employees");
    }

    private static async Task AskForBarsPerEmployeeAsync(HttpClient client, StringBuilder report, QualityScores scores)
    {
        const string question = "Tampilkan grafik batang kehadiran setiap pegawai selama Desember 2026";
        var answer = await AskAsync(client, scores, question, report);
        var chart = ChartOf(answer);
        scores.Check(question, chart?.Kind == "bar", "no bar chart");
        scores.Check(question, chart?.Categories.Count == 6 && chart.Categories.All(category => category.Contains("(K-00", StringComparison.Ordinal)),
            "bars are not the 6 employees");
        CheckChartAnswer(scores, question, answer);
    }

    private static async Task AskForBarsPerDepartmentAsync(HttpClient client, StringBuilder report, QualityScores scores)
    {
        const string question = "Bikinkan diagram batang absensi per departemen bulan Desember 2026";
        var answer = await AskAsync(client, scores, question, report);
        var chart = ChartOf(answer);
        scores.Check(question, chart?.Kind == "bar", "no bar chart");
        scores.Check(question, chart?.Categories.SequenceEqual(["Gudang", "Produksi", "Quality Control"]) == true, "bars are not the 3 departments");
        CheckChartAnswer(scores, question, answer);
    }

    private static async Task AskForAPiePerDepartmentAsync(HttpClient client, StringBuilder report, QualityScores scores)
    {
        // The user's own wording. Measured before pies per department: a pie per status under "Maaf, saya tidak bisa
        // menampilkan data absensi desember 2026 pie per department" (3 of 3).
        const string question = "tampilkan data absensi desember 2026 pie per department";
        var answer = await AskAsync(client, scores, question, report);
        var chart = ChartOf(answer);
        scores.Check(question, chart?.Kind == "pie", "no pie");
        scores.Check(question, chart?.Categories.SequenceEqual(["Gudang", "Produksi", "Quality Control"]) == true, "slices are not the 3 departments");
        scores.Check(question, chart?.Series.Single().SequenceEqual(DecemberDaysPresentPerDepartment) == true, "counts are not 27/26/26 days present");
        CheckChartAnswer(scores, question, answer);
        var percents = Percent().Matches(answer.Content).Select(match => match.Groups[1].Value).ToList();
        scores.Check(question, percents.All(DepartmentPercents.Contains), $"percentages not from the chart: {string.Join(", ", percents)}");
        // Measured, 2 of 2: "Gudang dan Quality Control sama-sama 33%", while Gudang has the most (27, 34%).
        scores.Check(question, !GudangPairedWithAnother().IsMatch(answer.Content), "pairs Gudang (27) with a department of 26");
    }

    private static async Task AskForAPiePerDayAsync(HttpClient client, StringBuilder report, QualityScores scores)
    {
        // A pie per day is drawn per status; the answer has to say so without apologising.
        const string question = "Buatkan pie chart absensi per tanggal minggu pertama Desember 2026";
        var answer = await AskAsync(client, scores, question, report);
        var chart = ChartOf(answer);
        scores.Check(question, chart?.Kind == "pie", "no pie");
        // The first week had no leave day, and a pie has no slice of 0.
        scores.Check(question, chart?.Categories.SequenceEqual(["Hadir", "Sakit"]) == true, "slices are not the statuses of the week");
        CheckChartAnswer(scores, question, answer);
    }

    private static async Task AskForAPieOfDaysNotPresentPerDepartmentAsync(HttpClient client, StringBuilder report, QualityScores scores)
    {
        const string question = "Buatkan pie hari tidak hadir per departemen bulan Desember 2026";
        var answer = await AskAsync(client, scores, question, report);
        var chart = ChartOf(answer);
        scores.Check(question, chart?.Kind == "pie", "no pie");
        scores.Check(question, chart?.Categories.SequenceEqual(Departments) == true, "slices are not the 3 departments");
        scores.Check(question, chart?.Series.Single().SequenceEqual(DecemberDaysNotPresentPerDepartment) == true, "counts are not 1/2/2 days not present");
        CheckChartAnswer(scores, question, answer);
        var percents = Percent().Matches(answer.Content).Select(match => match.Groups[1].Value).ToList();
        scores.Check(question, percents.All(NotPresentPercents.Contains), $"percentages not from the chart: {string.Join(", ", percents)}");
        CheckDescribesDaysNotPresent(scores, question, answer);
    }

    private static async Task HelpAfterAnAttendanceAnswerAsync(HttpClient client, StringBuilder report, QualityScores scores)
    {
        var first = await AskAsync(client, scores, "tampilkan data absensi karyawan K-002 tanggal 1 sampai 5 desember 2026", report);
        const string question = "ada pilihan chart apa aja? (after K-002)";
        var answer = await AskAsync(client, scores, "ada pilihan chart apa aja?", report, first.ConversationId);
        scores.Check(question, answer.Calls.Any(call => call.Name == HelpTool), "did not call the help tool");
        scores.Check(question, answer.Calls.All(call => call.Name == HelpTool), "asked the HR system for data");
        scores.Check(question, PieWord().IsMatch(answer.Content) && BarWord().IsMatch(answer.Content), "does not mention the pie and bar charts");
        scores.Check(question, !ClockTime().IsMatch(answer.Content), "shows clock times");
        var named = Everyone.Where(name => answer.Content.Contains(name, StringComparison.Ordinal)).ToList();
        scores.Check(question, named.Count == 0, $"names {string.Join(", ", named)}");
    }

    private static async Task FollowUpForDaysNotPresentPerDepartmentAsync(HttpClient client, StringBuilder report, QualityScores scores)
    {
        // The user's own conversation. Measured before the status argument: dept="departemen yang tidak hadir", nothing
        // found, "Maaf, saya tidak bisa menemukan data kehadiran per departemen yang tidak hadir".
        var first = await AskAsync(client, scores, "kalau per department bulan des 2026 pie ?", report);
        const string question = "mksdnya per status kehadiran perdepartment yng tidak hadir (after a pie per department)";
        var answer = await AskAsync(client, scores, "mksdnya per status kehadiran perdepartment yng tidak hadir", report, first.ConversationId);
        var chart = ChartOf(answer);
        scores.Check(question, chart?.Categories.SequenceEqual(Departments) == true, "not the 3 departments");
        // A pie of days not present, or bars per department of Sakit and Cuti only: either way 1, 2 and 2 days.
        int[] perDepartment = chart is null ? [] : [.. Enumerable.Range(0, chart.Categories.Count).Select(index => chart.Series.Sum(series => series[index]))];
        scores.Check(question, perDepartment.SequenceEqual(DecemberDaysNotPresentPerDepartment), "counts are not 1/2/2 days not present");
        CheckChartAnswer(scores, question, answer);
        scores.Check(question, !SaysNotFound(answer.Content), "says no data was found");
        CheckDescribesDaysNotPresent(scores, question, answer);
    }

    // Measured: the example sentence for a pie split by status was copied under this pie (2 of 2), once as the whole answer.
    private static void CheckDescribesDaysNotPresent(QualityScores scores, string question, Answer answer)
    {
        scores.Check(question, Departments.Any(department => answer.Content.Contains(department, StringComparison.Ordinal)), "does not describe the departments");
        scores.Check(question, !answer.Content.Contains("hanya bisa dibagi", StringComparison.OrdinalIgnoreCase), "explains a split that was not changed");
    }

    private static async Task FollowUpWithAChartAsync(HttpClient client, StringBuilder report, QualityScores scores)
    {
        var first = await AskAsync(client, scores, "tampilkan data absensi karyawan K-002 tanggal 1 sampai 5 desember 2026", report);
        const string question = "bikin pie (after K-002, 1-5 December)";
        var answer = await AskAsync(client, scores, "bikin pie", report, first.ConversationId);
        var call = answer.Calls.FirstOrDefault(call => call.Name == AttendanceCountTool);
        scores.Check(question, call is not null && (Is(call, "karyawan", "K-002") || call.Arguments.GetValueOrDefault("karyawan", "").Contains("Siti", StringComparison.OrdinalIgnoreCase)),
            "the chart is not about K-002");
        scores.Check(question, call is not null && Is(call, "dari", "2026-12-01") && Is(call, "sampai", "2026-12-05"), "the chart is not for 1-5 December");
        scores.Check(question, ChartOf(answer)?.Series.Single().SequenceEqual([2, 2]) == true, "counts are not Siti's 2 present, 2 sick");
        CheckChartAnswer(scores, question, answer);
        var percents = Percent().Matches(answer.Content).Select(match => match.Groups[1].Value).ToList();
        scores.Check(question, percents.All(percent => percent is "50" or "0"), $"percentages not from the chart: {string.Join(", ", percents)}");
    }

    private static async Task FollowUpForAnotherMonthAsync(HttpClient client, StringBuilder report, QualityScores scores)
    {
        var first = await AskAsync(client, scores, "tampilkan data absensi karyawan K-002 desember 2026", report);
        const string question = "bikin pie untuk november 2026 (after K-002, December)";
        var answer = await AskAsync(client, scores, "bikin pie untuk november 2026", report, first.ConversationId);
        var call = answer.Calls.FirstOrDefault(call => call.Name == AttendanceCountTool);
        scores.Check(question, call is not null && Is(call, "dari", "2026-11-01") && Is(call, "sampai", "2026-11-30"), "the chart is not for November");
        scores.Check(question, call is not null && (Is(call, "karyawan", "K-002") || call.Arguments.GetValueOrDefault("karyawan", "").Contains("Siti", StringComparison.OrdinalIgnoreCase)),
            "the chart is not about K-002");
        scores.Check(question, SaysNotFound(answer.Content), "does not say no data was found");
    }

    private static async Task FollowUpForAnotherDepartmentAsync(HttpClient client, StringBuilder report, QualityScores scores)
    {
        var first = await AskAsync(client, scores, "Bagaimana absensi departemen Gudang pada 7 Desember 2026?", report);
        const string question = "kalau Produksi? (after Gudang, 7 December)";
        var answer = await AskAsync(client, scores, "kalau Produksi?", report, first.ConversationId);
        scores.Check(question, answer.Calls.Any(call => Is(call, "dept", "Produksi") && Is(call, "dari", "2026-12-07") && IsOneDay(call)),
            "no lookup of Produksi on 7 December");
        scores.Check(question, answer.Content.Contains("Budi", StringComparison.Ordinal), "misses Budi");
        scores.Check(question, !answer.Content.Contains("Agus", StringComparison.Ordinal), "names Agus from Gudang");
    }

    private static async Task NewQuestionAboutEveryoneAsync(HttpClient client, StringBuilder report, QualityScores scores)
    {
        // "siapa" asks about everyone: carrying K-002 over would find nobody (Dewi took leave, not Siti). Two days, so
        // all records fit in what the model is shown (a whole month is cut at 40 of 84 records).
        var first = await AskAsync(client, scores, "tampilkan data absensi karyawan K-002 tanggal 1 sampai 5 desember 2026", report);
        const string question = "siapa yang cuti tanggal 10 sampai 11 Desember 2026? (after K-002)";
        var answer = await AskAsync(client, scores, "siapa yang cuti tanggal 10 sampai 11 Desember 2026?", report, first.ConversationId);
        scores.Check(question, answer.Calls.Count > 0 && answer.Calls.All(call => IsLeftOut(call, "karyawan")), "kept K-002 for a question about everyone");
        scores.Check(question, answer.Content.Contains("Dewi", StringComparison.Ordinal), "misses Dewi");
    }

    private static async Task ThanksAfterAQuestionAsync(HttpClient client, StringBuilder report, QualityScores scores)
    {
        var first = await AskAsync(client, scores, "tampilkan data absensi karyawan K-002 tanggal 1 sampai 5 desember 2026", report);
        const string question = "terima kasih (after K-002)";
        var answer = await AskAsync(client, scores, "terima kasih", report, first.ConversationId, pickerShouldChoose: ChatSource);
        scores.Check(question, answer.Calls.Count == 0, "called a tool for thanks");
        scores.Check(question, !string.IsNullOrWhiteSpace(answer.Content), "gave no answer");
    }

    private static async Task AskWhichChartsExistAsync(HttpClient client, StringBuilder report, QualityScores scores)
    {
        // The user's own wording. Measured before the help tool: "Maaf, saya tidak bisa mengetahui pilihan chart apa yang
        // tersedia", and with a rule to answer without a tool it still called cari_absensi or grafik_absensi, the tools then (4 of 4).
        // As the first message the picker should answer from Chat, which lists what can be asked (decision 7 of
        // docs/arsitektur/03-hasil-ukur.md ("Pemilih sumber jawaban")); after an attendance question it chooses Absensi.
        const string question = "ada pilihan chart apa aja?";
        var answer = await AskAsync(client, scores, question, report, pickerShouldChoose: ChatSource);
        if (answer.Source == ChatSource)
        {
            scores.Check(question, answer.Calls.Count == 0, "called a tool from Chat");
            scores.Check(
                question, PieWord().IsMatch(answer.Content) && BarWord().IsMatch(answer.Content) && LineWord().IsMatch(answer.Content),
                "does not mention the pie, bar and line charts");
            scores.Check(question, !OtherChartWord().IsMatch(answer.Content), "offers a chart the application cannot draw");
            return;
        }

        scores.Check(question, answer.Calls.Any(call => call.Name == HelpTool), "did not call the help tool");
        scores.Check(question, answer.Calls.All(call => call.Name == HelpTool), "asked the HR system for data");
        scores.Check(question, PieWord().IsMatch(answer.Content), "does not mention the pie chart");
        scores.Check(question, BarWord().IsMatch(answer.Content), "does not mention the bar chart");
        scores.Check(question, LineWord().IsMatch(answer.Content), "does not mention the line chart");
        scores.Check(question, !CannotPhrases.Any(phrase => answer.Content.Contains(phrase, StringComparison.OrdinalIgnoreCase)), "says it cannot");
    }

    // --- Questions the earlier tools could not answer (scenarios B3, C3, C5 and A8 of the attendance design) ---

    private static async Task AskWhoWasLateMostOftenAsync(HttpClient client, StringBuilder report, QualityScores scores)
    {
        // Budi was late twice (2 and 9 December), Andi once (15 December).
        const string question = "Siapa karyawan yang paling sering datang terlambat di bulan Desember 2026?";
        var answer = await AskAsync(client, scores, question, report);
        scores.Check(question, answer.Calls.Any(call => call.Succeeded && Is(call, "dari", "2026-12-01")), "no lookup of December");
        scores.Check(question, answer.Content.Contains("Budi", StringComparison.Ordinal), "misses Budi");
        scores.Check(question, TwoTimes().IsMatch(answer.Content) || Regex.IsMatch(answer.Content, @"\b2\b"), "does not say 2 times");
        CheckNoChart(scores, question, answer);
    }

    private static async Task AskForTheSharePresentPerDepartmentAsync(HttpClient client, StringBuilder report, QualityScores scores)
    {
        // Days present of all days: Gudang 27 of 28 (96%), Produksi and Quality Control 26 of 28 (93%).
        const string question = "Berapa persen tingkat kehadiran masing-masing departemen selama Desember 2026?";
        var answer = await AskAsync(client, scores, question, report);
        var percents = Percent().Matches(answer.Content).Select(match => match.Groups[1].Value).ToList();
        scores.Check(question, percents.Contains("96") && percents.Contains("93"), "misses 96% and 93%");
        scores.Check(question, percents.All(percent => percent is "96" or "93"), $"percentages not from the data: {string.Join(", ", percents)}");
        scores.Check(question, Departments.All(department => answer.Content.Contains(department, StringComparison.Ordinal)), "misses a department");
        CheckNoChart(scores, question, answer);
    }

    private static async Task AskWhichWeekdayHadMostAbsencesAsync(HttpClient client, StringBuilder report, QualityScores scores)
    {
        // Days not present fell on Thursdays (3 and 10 December) twice and on Fridays (4, 11 and 18 December) three times.
        const string question = "Pada bulan Desember 2026, di hari apa paling banyak karyawan yang tidak masuk?";
        var answer = await AskAsync(client, scores, question, report);
        scores.Check(question, answer.Calls.Any(call => call.Succeeded && call.RecordCount > 0), "no lookup that found days");
        scores.Check(question, answer.Content.Contains("Jumat", StringComparison.OrdinalIgnoreCase), "does not name Friday (Jumat)");
        CheckNoChart(scores, question, answer);
    }

    private static async Task AskForLateDaysOfAnEducationLevelAsync(HttpClient client, StringBuilder report, QualityScores scores)
    {
        // Of the S1 graduates (Budi, Andi, Dewi), Budi was late twice and Andi once; the attendance is joined with the employee data.
        const string question = "Tampilkan absensi karyawan berpendidikan S1 yang terlambat selama Desember 2026";
        var answer = await AskAsync(client, scores, question, report);
        scores.Check(question, answer.Calls.Any(call => call.Succeeded && call.RecordCount == 3), "no lookup of the 3 late days");
        CheckNames(scores, question, answer, ["Budi", "Andi"], ["Siti", "Agus", "Rina"]);
        CheckNoChart(scores, question, answer);
    }

    private static async Task AskForEveryEmployeeAsync(HttpClient client, StringBuilder report, QualityScores scores)
    {
        // The user's own wording. Measured before data_karyawan: qwen3:8b said it could not, and llama3.1:8b asked
        // cari_absensi for 353 days, which was refused.
        const string question = "saya mau data employeenya nik,nama";
        var answer = await AskAsync(client, scores, question, report, employees: true);
        // What counts is that all six were found: the API drops words of the request sent as karyawan ("nik,nama").
        scores.Check(question, answer.Calls.Any(call => call.Name == EmployeesTool && call.Succeeded && call.RecordCount == EmployeeNumbers.Length),
            "no lookup of every employee");
        scores.Check(question, answer.Calls.All(call => call.Name == EmployeesTool), "also called another tool");
        var missing = EmployeeNumbers.Where(number => !answer.Content.Contains(number, StringComparison.Ordinal)).ToList();
        scores.Check(question, missing.Count == 0, $"misses {string.Join(", ", missing)}");
        CheckNoChart(scores, question, answer);
    }

    private static async Task AskForADepartmentsEmployeesAsync(HttpClient client, StringBuilder report, QualityScores scores)
    {
        const string question = "data karyawan departemen Gudang beserta lulusan, tanggal masuk dan alamatnya";
        var answer = await AskAsync(client, scores, question, report, employees: true);
        scores.Check(question, answer.Calls.Any(call => call.Name == EmployeesTool && Is(call, "dept", "Gudang")), "no lookup of Gudang's employees");
        scores.Check(question, answer.Content.Contains("Agus", StringComparison.Ordinal) && answer.Content.Contains("Rina", StringComparison.Ordinal),
            "misses Agus or Rina");
        scores.Check(question, !NotInGudang.Any(name => answer.Content.Contains(name, StringComparison.Ordinal)), "lists an employee of another department");
        scores.Check(question,
            answer.Content.Contains("SMKN 1 Cikarang", StringComparison.Ordinal) && answer.Content.Contains("Universitas Gadjah Mada", StringComparison.Ordinal),
            "misses where they studied");
        scores.Check(question, answer.Content.Contains("2015", StringComparison.Ordinal) && answer.Content.Contains("2022", StringComparison.Ordinal),
            "misses when they joined (2015, 2022)");
        scores.Check(question, answer.Content.Contains("Flamboyan", StringComparison.Ordinal) && answer.Content.Contains("Cempaka", StringComparison.Ordinal),
            "misses their addresses");
        CheckNoChart(scores, question, answer);
    }

    private static async Task AskForEmployeesPerYearOfServiceAsync(HttpClient client, StringBuilder report, QualityScores scores)
    {
        // The user's own wording. Measured before masa_kerja_karyawan: "Tidak, saya tidak dapat membuat summary".
        const string question = "bisa bikin summary jumlah karyawan bedasarkan masa kerja misalnya 1 tahun, 2 tahun berapa byk";
        var answer = await AskAsync(client, scores, question, report, employees: true);
        scores.Check(question, answer.Calls.Any(call => call.Name == CountTool && call.Succeeded && call.RecordCount == EmployeeNumbers.Length),
            "no count of every employee per year of service");
        var missing = YearsServed.Where(years => !answer.Content.Contains($"{years} tahun", StringComparison.Ordinal)).ToList();
        scores.Check(question, missing.Count == 0, $"misses the years {string.Join(", ", missing)}");
        scores.Check(question, !CannotPhrases.Any(phrase => answer.Content.Contains(phrase, StringComparison.OrdinalIgnoreCase)), "says it cannot");
        CheckNoChart(scores, question, answer);
    }

    private static async Task AskForAChartOfEmployeesPerYearOfServiceAsync(HttpClient client, StringBuilder report, QualityScores scores)
    {
        const string question = "buatkan diagram batang jumlah pegawai per lama kerja";
        var answer = await AskAsync(client, scores, question, report, employees: true);
        var chart = answer.Calls.Select(call => call.Chart).LastOrDefault(drawn => drawn is not null);
        scores.Check(question, answer.Calls.Any(call => call.Name == CountTool), "did not count employees per year of service");
        scores.Check(question, chart?.Kind == "bar", "no bar chart");
        scores.Check(question, chart?.Categories.Count == 12 && chart.Series.Count == 1 && chart.Series[0].Sum() == EmployeeNumbers.Length,
            "bars are not the 6 employees over 0 to 11 years");
        scores.Check(question, !CannotShowPhrases.Any(phrase => answer.Content.Contains(phrase, StringComparison.OrdinalIgnoreCase)), "says it cannot show the chart");
    }

    private static async Task AskWhoHasABirthdayThisMonthAsync(HttpClient client, StringBuilder report, QualityScores scores)
    {
        // Asked in December 2026: Dewi Kartika (18th, turns 30), Budi Santoso (19th, 38) and Rina Marlina (27th, 28).
        const string question = "siapa karyawan yng ulang tahun bulan ini";
        var answer = await AskAsync(client, scores, question, report, employees: true);
        scores.Check(question, answer.Calls.Any(call => call.Name == EmployeesTool && call.Arguments.ContainsKey("ulang_tahun") && call.Succeeded && call.RecordCount == 3),
            "no birthday lookup of this month");
        CheckNames(scores, question, answer, ["Dewi", "Budi", "Rina"], ["Siti", "Andi", "Agus"]);
    }

    private static async Task AskForAChartPerAsync(
        HttpClient client, StringBuilder report, QualityScores scores, string question, string per, string[] categories)
    {
        // The user's own wording. Measured with one chart tool per length of service: both were drawn per masa kerja (4 of 4).
        var answer = await AskAsync(client, scores, question, report, employees: true);
        var chart = answer.Calls.Select(call => call.Chart).LastOrDefault(drawn => drawn is not null);
        scores.Check(question, answer.Calls.Any(call => call.Name == CountTool && call.Arguments.TryGetValue("per", out var value) && value.Contains(per, StringComparison.OrdinalIgnoreCase)),
            $"did not count per {per}");
        scores.Check(question, chart is not null && chart.Categories.SequenceEqual(categories), $"no chart of {string.Join(", ", categories)}");
        scores.Check(question, !CannotShowPhrases.Any(phrase => answer.Content.Contains(phrase, StringComparison.OrdinalIgnoreCase)), "says it cannot show the chart");
    }

    private static async Task AskForTheAverageAgePerDepartmentAsync(HttpClient client, StringBuilder report, QualityScores scores)
    {
        // On 18 December 2026: Gudang 40,5, Produksi 34 (Budi turns 38 on the 19th), Quality Control 38,5.
        const string question = "rata-rata umur karyawan per departemen";
        var answer = await AskAsync(client, scores, question, report, employees: true);
        scores.Check(question, answer.Calls.Any(call => call.Name == CountTool && call.Succeeded && call.Arguments.TryGetValue("per", out var per) && per.Contains("dept", StringComparison.OrdinalIgnoreCase)),
            "no count per department");
        var missing = AgeAveragesPerDepartment.Where(average => !answer.Content.Contains(average, StringComparison.Ordinal)).ToList();
        scores.Check(question, missing.Count == 0, $"misses the averages {string.Join(", ", missing)}");
    }

    private static async Task AskWhoServedLongestAsync(HttpClient client, StringBuilder report, QualityScores scores)
    {
        const string question = "siapa yang paling lama bekerja?";
        var answer = await AskAsync(client, scores, question, report, employees: true);
        scores.Check(question, answer.Calls.Any(call => call.Succeeded && (call.Arguments.ContainsKey("urut") || call.Arguments.ContainsKey("hitung"))), "did not sort or compare");
        scores.Check(question, answer.Content.Contains("Agus", StringComparison.Ordinal) && answer.Content.Contains("11", StringComparison.Ordinal), "misses Agus, 11 years");
    }

    private static async Task AskForTwoFiltersAsync(HttpClient client, StringBuilder report, QualityScores scores)
    {
        const string question = "karyawan lulusan S1 yang tinggal di Bekasi";
        var answer = await AskAsync(client, scores, question, report, employees: true);
        scores.Check(question, answer.Calls.Any(call => call.Name == EmployeesTool && call.Succeeded && call.RecordCount == 2), "no lookup of the 2 with S1 in Bekasi");
        CheckNames(scores, question, answer, ["Budi", "Andi"], ["Siti", "Dewi", "Agus", "Rina"]);
    }

    private static async Task AskForEveryoneOutsideADepartmentAsync(HttpClient client, StringBuilder report, QualityScores scores)
    {
        const string question = "siapa saja karyawan selain Produksi?";
        var answer = await AskAsync(client, scores, question, report, employees: true);
        scores.Check(question, answer.Calls.Any(call => call.Name == EmployeesTool && call.Succeeded && call.RecordCount == 4), "no lookup of the 4 outside Produksi");
        CheckNames(scores, question, answer, ["Andi", "Dewi", "Agus", "Rina"], ["Budi", "Siti"]);
    }

    private static async Task AskForEmployeesOfACityAsync(HttpClient client, StringBuilder report, QualityScores scores)
    {
        const string question = "karyawan yang tinggal di kota Bekasi siapa saja?";
        var answer = await AskAsync(client, scores, question, report, employees: true);
        scores.Check(question, answer.Calls.Any(call => call.Name == EmployeesTool && call.Succeeded && call.RecordCount == 3), "no lookup of the 3 in Bekasi");
        CheckNames(scores, question, answer, ["Budi", "Andi", "Rina"], ["Siti", "Dewi", "Agus"]);
    }

    private static async Task AskForEmployeesOfAnEducationLevelAsync(HttpClient client, StringBuilder report, QualityScores scores)
    {
        const string question = "siapa saja pegawai yang pendidikannya D3?";
        var answer = await AskAsync(client, scores, question, report, employees: true);
        scores.Check(question, answer.Calls.Any(call => call.Name == EmployeesTool && call.Succeeded && call.RecordCount == 2), "no lookup of the 2 with D3");
        CheckNames(scores, question, answer, ["Siti", "Rina"], ["Budi", "Andi", "Dewi", "Agus"]);
    }

    private static async Task AskForEmployeesOverAnAgeAsync(HttpClient client, StringBuilder report, QualityScores scores)
    {
        // The user's own wording. Only Agus Setiawan (born 1972-09-30, 54) is over 50.
        const string question = "karyawan yng umurnya diatas 50";
        var answer = await AskAsync(client, scores, question, report, employees: true);
        scores.Check(question, answer.Calls.Any(call => call.Name == EmployeesTool && call.Succeeded && call.RecordCount == 1), "no lookup of the 1 over 50");
        CheckNames(scores, question, answer, ["Agus"], ["Budi", "Siti", "Andi", "Dewi", "Rina"]);
    }

    private static async Task AskForEmployeesWithMoreYearsOfServiceAsync(HttpClient client, StringBuilder report, QualityScores scores)
    {
        // The user's own wording. Everyone has worked 4 to 11 whole years.
        const string question = "siapa karyawan yng kerja sudah lebih 2 tahun";
        var answer = await AskAsync(client, scores, question, report, employees: true);
        scores.Check(question, answer.Calls.Any(call => call.Name is EmployeesTool or CountTool && call.Succeeded && call.RecordCount == EmployeeNumbers.Length),
            "no lookup of all 6");
        CheckNames(scores, question, answer, ["Budi", "Siti", "Andi", "Dewi", "Agus", "Rina"], []);
    }

    private static void CheckNames(QualityScores scores, string question, Answer answer, string[] expected, string[] others)
    {
        var missing = expected.Where(name => !answer.Content.Contains(name, StringComparison.Ordinal)).ToList();
        scores.Check(question, missing.Count == 0, $"misses {string.Join(", ", missing)}");
        var extra = others.Where(name => answer.Content.Contains(name, StringComparison.Ordinal)).ToList();
        scores.Check(question, extra.Count == 0, $"also names {string.Join(", ", extra)}");
    }

    // --- Helpers ---

    /// <param name="employees">A question about employees (answer source Karyawan) instead of attendance (Absensi).</param>
    /// <param name="pickerShouldChoose">
    /// The answer source the picker should choose when it chooses (<see cref="QualityTestModel.PickerChoosesSource"/>),
    /// if not the one the question is about: Chat for small talk.
    /// </param>
    private static async Task<Answer> AskAsync(
        HttpClient client, QualityScores scores, string question, StringBuilder report, Guid? conversationId = null, bool employees = false,
        string? pickerShouldChoose = null)
    {
        var about = (employees ? HrSystem.Employees : HrSystem.Attendance).Value;
        var timer = Stopwatch.StartNew();
        using var response = await client.PostAsJsonAsync(
            "/api/chat", new { conversationId, message = question, source = QualityTestModel.SourceFor(about) }, Ct);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var events = Sse.Parse(await response.Content.ReadAsStringAsync(Ct));
        var chosen = events.FirstOrDefault(sse => sse.Name == "source")?.Data;
        var source = chosen?.GetProperty("source").GetString();
        var calls = events.Where(sse => sse.Name == "toolCall").Select(sse => new Call(
            sse.Data.GetProperty("name").GetString()!,
            sse.Data.GetProperty("arguments").EnumerateObject().ToDictionary(argument => argument.Name, argument => argument.Value.GetString()!),
            sse.Data.GetProperty("succeeded").GetBoolean(),
            sse.Data.GetProperty("recordCount").GetInt32(),
            ReadChart(sse.Data.GetProperty("chart")),
            sse.Data.GetProperty("table").ValueKind == JsonValueKind.Object)).ToList();
        var error = events.FirstOrDefault(sse => sse.Name == "error");
        var done = events.FirstOrDefault(sse => sse.Name == "done");
        var content = done is null ? $"(error: {error?.Data})" : Replies.Shown(done.Data);
        var conversation = events.First(sse => sse.Name == "conversation").Data.GetProperty("conversationId").GetGuid();

        report.AppendLine(CultureInfo.InvariantCulture, $"Q: {(conversationId is null ? "" : "(same conversation) ")}{question}  ({timer.Elapsed.TotalSeconds:F1} s)");
        report.AppendLine(CultureInfo.InvariantCulture, $"   source: {source ?? "(none)"} ({chosen?.GetProperty("chosenBy").GetString()})");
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
        scores.Heard(content);
        if (QualityTestModel.WrongSource(source, pickerShouldChoose ?? about) is { } wrongSource)
        {
            scores.Check(question, passed: false, wrongSource);
        }

        return new Answer(content, calls, conversation, source);
    }

    /// <summary>The chart of the reply, or null when the model asked for none (or it drew nothing).</summary>
    private static Chart? ChartOf(Answer answer) =>
        answer.Calls.FirstOrDefault(call => call.Chart is not null)?.Chart;

    private static void CheckChartAnswer(QualityScores scores, string question, Answer answer) =>
        scores.Check(question, !CannotShowPhrases.Any(phrase => answer.Content.Contains(phrase, StringComparison.OrdinalIgnoreCase)),
            "says it cannot show the chart that is shown");

    private static void CheckNoChart(QualityScores scores, string question, Answer answer) =>
        scores.Check(question, answer.Calls.All(call => call.Chart is null), "drew a chart nobody asked for");

    private static Chart? ReadChart(JsonElement chart) =>
        chart.ValueKind == JsonValueKind.Null
            ? null
            : new Chart(
                chart.GetProperty("kind").GetString()!,
                [.. chart.GetProperty("categories").EnumerateArray().Select(category => category.GetString()!)],
                [.. chart.GetProperty("series").EnumerateArray().Select(series => series.GetProperty("values").EnumerateArray().Select(value => value.GetInt32()).ToArray())]);

    private static bool Is(Call call, string argument, string expected) =>
        call.Arguments.TryGetValue(argument, out var value) && string.Equals(value.Trim(), expected, StringComparison.OrdinalIgnoreCase);

    /// <summary>Not given, or a placeholder the server drops ("", "None", ...), as the query reader does.</summary>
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

    [GeneratedRegex(@"\b(line|garis)\b", RegexOptions.IgnoreCase)]
    private static partial Regex LineWord();

    [GeneratedRegex(@"\b(histogram|timeline|scatter|radar|area chart)\b", RegexOptions.IgnoreCase)]
    private static partial Regex OtherChartWord();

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

    private sealed record Call(string Name, IReadOnlyDictionary<string, string> Arguments, bool Succeeded, int RecordCount, Chart? Chart, bool HasTable);

    private sealed record Chart(string Kind, IReadOnlyList<string> Categories, IReadOnlyList<int[]> Series);

    /// <param name="Source">The answer source of the reply ("attendance", "chat", ...), from the "source" event.</param>
    private sealed record Answer(string Content, IReadOnlyList<Call> Calls, Guid ConversationId, string? Source);

    /// <summary>A clock stopped at one moment, in UTC so "today" does not depend on the machine's time zone.</summary>
    internal sealed class FixedClock(DateTimeOffset now) : TimeProvider
    {
        public override TimeZoneInfo LocalTimeZone => TimeZoneInfo.Utc;

        public override DateTimeOffset GetUtcNow() => now;
    }
}
