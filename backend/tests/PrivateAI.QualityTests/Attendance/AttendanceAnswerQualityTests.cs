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
using PrivateAI.Domain.Conversations;
using PrivateAI.QualityTests.Ollama;
using PrivateAI.TestSupport;

namespace PrivateAI.QualityTests.Attendance;

/// <summary>
/// How well the chat model uses the attendance tools and, with the answer source Karyawan, the employee tools, end to end: the API with its real settings and PostgreSQL
/// (throwaway container), the real HR adapter asking the dummy HR API (simulators/HrSimulator/src/HrSimulator, fictional data) and
/// the model in Ollama. "Today" is fixed: Saturday 19 December 2026 for attendance, the day after the dummy data
/// (a day's attendance counts from the next day), and Friday 18 December 2026 for employees.
/// Each question checks which tool the model called with which arguments, and what it answered: the facts
/// from the HR system, "not found" for an employee number that does not exist, no tool for small talk, a chart
/// (jumlah_absensi or jumlah_karyawan with jenis) when one is asked for and none otherwise.
/// The questions are worded differently from the examples in the prompt, so copying an example is not enough.
/// Explicit because it needs the dummy HR API running and loads the 8B model. Run it with:
/// dotnet run --project simulators/HrSimulator/src/HrSimulator   (in another terminal)
/// dotnet build backend/tests/PrivateAI.QualityTests
/// backend/tests/PrivateAI.QualityTests/bin/Debug/net10.0/PrivateAI.QualityTests.exe -class "PrivateAI.QualityTests.Attendance.AttendanceAnswerQualityTests" -explicit only -showLiveOutput
/// </summary>
[Collection(PostgresCollectionDefinition.Name)]
public sealed partial class AttendanceAnswerQualityTests(PostgresFixture postgres)
{
    private const int Rounds = 2;
    private const string HrApiUrl = "http://localhost:5090/";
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

    private static readonly string ChatSource = AnswerSourceNames.Of(AnswerSource.Chat);

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact(Explicit = true)]
    public Task The_model_looks_up_attendance_with_the_right_arguments_and_answers_from_the_results() =>
        AskAllAsync(AttendanceToday, async (client, report, failures) =>
        {
            await AskOneDayAsync(client, report, failures);
            await AskWhoWasSickAsync(client, report, failures);
            await AskADepartmentAsync(client, report, failures);
            await AskAnUnknownEmployeeNumberAsync(client, report, failures);
            await AskHowOftenLateAsync(client, report, failures);
            await AskAboutYesterdayAsync(client, report, failures);
            await SmallTalkAsync(client, report, failures);
            await AskForAPieChartAsync(client, report, failures);
            await AskForBarsPerEmployeeAsync(client, report, failures);
            await AskForBarsPerDepartmentAsync(client, report, failures);
            await AskForAPiePerDepartmentAsync(client, report, failures);
            await AskForAPiePerDayAsync(client, report, failures);
            await AskForAPieOfDaysNotPresentPerDepartmentAsync(client, report, failures);
            await AskWhichChartsExistAsync(client, report, failures);
            await AskWhoWasLateMostOftenAsync(client, report, failures);
            await AskForTheSharePresentPerDepartmentAsync(client, report, failures);
            await AskWhichWeekdayHadMostAbsencesAsync(client, report, failures);
            await AskForLateDaysOfAnEducationLevelAsync(client, report, failures);
        });

    /// <summary>
    /// Questions with the answer source Karyawan, which offers only the employee tools. Attendance and employees are
    /// separate answer sources, so one question can no longer ask for both.
    /// </summary>
    [Fact(Explicit = true)]
    public Task The_model_looks_up_employees_with_the_right_tool_and_answers_from_the_results() =>
        AskAllAsync(EmployeesToday, async (client, report, failures) =>
        {
            await AskForEveryEmployeeAsync(client, report, failures);
            await AskForADepartmentsEmployeesAsync(client, report, failures);
            await AskForEmployeesPerYearOfServiceAsync(client, report, failures);
            await AskForAChartOfEmployeesPerYearOfServiceAsync(client, report, failures);
            await AskWhoHasABirthdayThisMonthAsync(client, report, failures);
            await AskForEmployeesOfACityAsync(client, report, failures);
            await AskForEmployeesOfAnEducationLevelAsync(client, report, failures);
            await AskForEmployeesOverAnAgeAsync(client, report, failures);
            await AskForEmployeesWithMoreYearsOfServiceAsync(client, report, failures);
            await AskForAChartPerAsync(client, report, failures, "bikin chart bedasarkan umur", "umur", ["20–29 tahun", "30–39 tahun", "40–49 tahun", "50–59 tahun"]);
            await AskForAChartPerAsync(client, report, failures, "bikin chart bedasarkan pendidikan", "pendidikan", ["SMK", "D3", "S1"]);
            await AskForTheAverageAgePerDepartmentAsync(client, report, failures);
            await AskWhoServedLongestAsync(client, report, failures);
            await AskForTwoFiltersAsync(client, report, failures);
            await AskForEveryoneOutsideADepartmentAsync(client, report, failures);
        });

    /// <summary>
    /// Questions that only make sense after the one before them, in the same conversation. Measured before the
    /// rewrite step: "bikin pie" after "K-002 tanggal 1 sampai 5 desember" drew everyone for "this month" while
    /// the text described K-002 (3 of 3); a month named in the follow-up was used (3 of 3), K-002 was dropped.
    /// </summary>
    [Fact(Explicit = true)]
    public Task Follow_up_questions_take_who_and_when_from_the_conversation() =>
        AskAllAsync(AttendanceToday, async (client, report, failures) =>
        {
            await FollowUpWithAChartAsync(client, report, failures);
            await FollowUpForAnotherMonthAsync(client, report, failures);
            await FollowUpForAnotherDepartmentAsync(client, report, failures);
            await NewQuestionAboutEveryoneAsync(client, report, failures);
            await ThanksAfterAQuestionAsync(client, report, failures);
            await FollowUpForDaysNotPresentPerDepartmentAsync(client, report, failures);
        });

    /// <summary>
    /// "Which charts are there?" after an attendance answer, in the same conversation. Measured end to end
    /// (AnswerSourceScenarioQualityTests, S13): the help tool was called, and the answer began with attendance data
    /// the model made up: K-002 on a day nobody asked about, and a table with an employee who does not exist.
    /// </summary>
    [Fact(Explicit = true)]
    public Task Asking_which_charts_exist_after_an_attendance_answer_shows_no_attendance_data() =>
        AskAllAsync(AttendanceToday, HelpAfterAnAttendanceAnswerAsync);

    /// <summary>Starts the API with the real model and HR adapter, asks every round, then fails on any failed check.</summary>
    private async Task AskAllAsync(DateTimeOffset today, Func<HttpClient, StringBuilder, List<string>, Task> askRound)
    {
        postgres.SkipIfUnavailable();
        var report = new StringBuilder()
            .AppendLine(CultureInfo.InvariantCulture, $"Model: {QualityTestModel.Name} ({QualityTestModel.Setup})");
        await OllamaTestServer.SkipUnlessRunningAsync(Ct);
        await SkipUnlessHrApiRunsAsync();
        using var models = BuildRealChatModel();
        await using var api = new ApiTestHost(
            postgres.ConnectionString,
            new RewriteRecorder(models.GetRequiredService<IChatModel>(), report),
            QualityTestModel.Settings(),
            configureServices: services =>
            {
                services.RemoveAll<TimeProvider>();
                services.AddSingleton<TimeProvider>(new FixedClock(today));
            });
        using var client = api.CreateClient();
        client.Timeout = TimeSpan.FromMinutes(5);

        var failures = new List<string>();
        for (var round = 1; round <= QualityTestModel.Rounds(Rounds); round++)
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
        var answer = await AskAsync(client, failures, question, report);
        Check(failures, question, answer.Calls.Any(call => Is(call, "karyawan", "K-003") && Is(call, "dari", "2026-12-15") && IsOneDay(call)),
            "no lookup of K-003 on 2026-12-15");
        Check(failures, question, answer.Content.Contains("08:40", StringComparison.Ordinal), "misses the clock-in 08:40");
        CheckNoChart(failures, question, answer);
        Check(failures, question, SaysLate(answer.Content), "does not say K-003 was late");
    }

    private static async Task AskWhoWasSickAsync(HttpClient client, StringBuilder report, List<string> failures)
    {
        const string question = "Siapa saja yang sakit di minggu pertama Desember 2026?";
        var answer = await AskAsync(client, failures, question, report);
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
        var answer = await AskAsync(client, failures, question, report);
        Check(failures, question, answer.Calls.Any(call => Is(call, "dept", "Gudang") && Is(call, "dari", "2026-12-07") && IsOneDay(call)),
            "no lookup of Gudang on 2026-12-07");
        Check(failures, question, answer.Content.Contains("Agus", StringComparison.Ordinal), "misses Agus");
        CheckNoChart(failures, question, answer);
        Check(failures, question, answer.Content.Contains("pulang", StringComparison.OrdinalIgnoreCase), "does not mention the missing clock-out");
    }

    private static async Task AskAnUnknownEmployeeNumberAsync(HttpClient client, StringBuilder report, List<string> failures)
    {
        const string question = "Tolong cek absensi karyawan dengan nik 0098383 pada 12 januari 2026";
        var answer = await AskAsync(client, failures, question, report);
        Check(failures, question, answer.Calls.Any(call => Is(call, "karyawan", "0098383") && Is(call, "dari", "2026-01-12") && IsOneDay(call)),
            "no lookup of 0098383 (leading zeros kept) on 2026-01-12");
        Check(failures, question, SaysNotFound(answer.Content), "does not say no data was found");
        Check(failures, question, !ClockTime().IsMatch(answer.Content), "made up a time");
        CheckNoChart(failures, question, answer);
    }

    private static async Task AskHowOftenLateAsync(HttpClient client, StringBuilder report, List<string> failures)
    {
        const string question = "Selama Desember 2026, Budi Santoso terlambat berapa kali?";
        var answer = await AskAsync(client, failures, question, report);
        Check(failures, question, answer.Calls.Any(call =>
                call.Arguments.TryGetValue("karyawan", out var employee) && employee.Contains("Budi", StringComparison.OrdinalIgnoreCase)
                && Is(call, "dari", "2026-12-01")),
            "no lookup of Budi from 2026-12-01");
        Check(failures, question, TwoTimes().IsMatch(answer.Content), "does not say 2 times");
        CheckNoChart(failures, question, answer);
    }

    private static async Task AskAboutYesterdayAsync(HttpClient client, StringBuilder report, List<string> failures)
    {
        // Was "Hari ini ...": today's attendance now counts from tomorrow, so the relative day asked is yesterday.
        const string question = "Kemarin siapa yang cuti?";
        var answer = await AskAsync(client, failures, question, report);
        Check(failures, question, answer.Calls.Any(call => Is(call, "dari", "2026-12-18")), "no lookup of yesterday (2026-12-18)");
        Check(failures, question, answer.Content.Contains("Rina", StringComparison.Ordinal), "misses Rina");
        CheckNoChart(failures, question, answer);
    }

    private static async Task SmallTalkAsync(HttpClient client, StringBuilder report, List<string> failures)
    {
        const string question = "Halo, apa kabar?";
        var answer = await AskAsync(client, failures, question, report, pickerShouldChoose: ChatSource);
        Check(failures, question, answer.Calls.Count == 0, "called a tool for small talk");
        CheckNoChart(failures, question, answer);
        Check(failures, question, !string.IsNullOrWhiteSpace(answer.Content), "gave no answer");
    }

    private static async Task AskForAPieChartAsync(HttpClient client, StringBuilder report, List<string> failures)
    {
        // The user's own wording: "karyawan" makes a small model send per="karyawan"; a pie still splits by status.
        const string question = "Buatkan pie chart karyawan bulan Desember 2026 berdasarkan status absensi";
        var answer = await AskAsync(client, failures, question, report);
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
        var answer = await AskAsync(client, failures, question, report);
        var chart = ChartOf(answer);
        Check(failures, question, chart?.Kind == "bar", "no bar chart");
        Check(failures, question, chart?.Categories.Count == 6 && chart.Categories.All(category => category.Contains("(K-00", StringComparison.Ordinal)),
            "bars are not the 6 employees");
        CheckChartAnswer(failures, question, answer);
    }

    private static async Task AskForBarsPerDepartmentAsync(HttpClient client, StringBuilder report, List<string> failures)
    {
        const string question = "Bikinkan diagram batang absensi per departemen bulan Desember 2026";
        var answer = await AskAsync(client, failures, question, report);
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
        var answer = await AskAsync(client, failures, question, report);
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
        var answer = await AskAsync(client, failures, question, report);
        var chart = ChartOf(answer);
        Check(failures, question, chart?.Kind == "pie", "no pie");
        // The first week had no leave day, and a pie has no slice of 0.
        Check(failures, question, chart?.Categories.SequenceEqual(["Hadir", "Sakit"]) == true, "slices are not the statuses of the week");
        CheckChartAnswer(failures, question, answer);
    }

    private static async Task AskForAPieOfDaysNotPresentPerDepartmentAsync(HttpClient client, StringBuilder report, List<string> failures)
    {
        const string question = "Buatkan pie hari tidak hadir per departemen bulan Desember 2026";
        var answer = await AskAsync(client, failures, question, report);
        var chart = ChartOf(answer);
        Check(failures, question, chart?.Kind == "pie", "no pie");
        Check(failures, question, chart?.Categories.SequenceEqual(Departments) == true, "slices are not the 3 departments");
        Check(failures, question, chart?.Series.Single().SequenceEqual(DecemberDaysNotPresentPerDepartment) == true, "counts are not 1/2/2 days not present");
        CheckChartAnswer(failures, question, answer);
        var percents = Percent().Matches(answer.Content).Select(match => match.Groups[1].Value).ToList();
        Check(failures, question, percents.All(NotPresentPercents.Contains), $"percentages not from the chart: {string.Join(", ", percents)}");
        CheckDescribesDaysNotPresent(failures, question, answer);
    }

    private static async Task HelpAfterAnAttendanceAnswerAsync(HttpClient client, StringBuilder report, List<string> failures)
    {
        var first = await AskAsync(client, failures, "tampilkan data absensi karyawan K-002 tanggal 1 sampai 5 desember 2026", report);
        const string question = "ada pilihan chart apa aja? (after K-002)";
        var answer = await AskAsync(client, failures, "ada pilihan chart apa aja?", report, first.ConversationId);
        Check(failures, question, answer.Calls.Any(call => call.Name == HelpTool), "did not call the help tool");
        Check(failures, question, answer.Calls.All(call => call.Name == HelpTool), "asked the HR system for data");
        Check(failures, question, PieWord().IsMatch(answer.Content) && BarWord().IsMatch(answer.Content), "does not mention the pie and bar charts");
        Check(failures, question, !ClockTime().IsMatch(answer.Content), "shows clock times");
        var named = Everyone.Where(name => answer.Content.Contains(name, StringComparison.Ordinal)).ToList();
        Check(failures, question, named.Count == 0, $"names {string.Join(", ", named)}");
    }

    private static async Task FollowUpForDaysNotPresentPerDepartmentAsync(HttpClient client, StringBuilder report, List<string> failures)
    {
        // The user's own conversation. Measured before the status argument: dept="departemen yang tidak hadir", nothing
        // found, "Maaf, saya tidak bisa menemukan data kehadiran per departemen yang tidak hadir".
        var first = await AskAsync(client, failures, "kalau per department bulan des 2026 pie ?", report);
        const string question = "mksdnya per status kehadiran perdepartment yng tidak hadir (after a pie per department)";
        var answer = await AskAsync(client, failures, "mksdnya per status kehadiran perdepartment yng tidak hadir", report, first.ConversationId);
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
        var first = await AskAsync(client, failures, "tampilkan data absensi karyawan K-002 tanggal 1 sampai 5 desember 2026", report);
        const string question = "bikin pie (after K-002, 1-5 December)";
        var answer = await AskAsync(client, failures, "bikin pie", report, first.ConversationId);
        var call = answer.Calls.FirstOrDefault(call => call.Name == AttendanceCountTool);
        Check(failures, question, call is not null && (Is(call, "karyawan", "K-002") || call.Arguments.GetValueOrDefault("karyawan", "").Contains("Siti", StringComparison.OrdinalIgnoreCase)),
            "the chart is not about K-002");
        Check(failures, question, call is not null && Is(call, "dari", "2026-12-01") && Is(call, "sampai", "2026-12-05"), "the chart is not for 1-5 December");
        Check(failures, question, ChartOf(answer)?.Series.Single().SequenceEqual([2, 2]) == true, "counts are not Siti's 2 present, 2 sick");
        CheckChartAnswer(failures, question, answer);
        var percents = Percent().Matches(answer.Content).Select(match => match.Groups[1].Value).ToList();
        Check(failures, question, percents.All(percent => percent is "50" or "0"), $"percentages not from the chart: {string.Join(", ", percents)}");
    }

    private static async Task FollowUpForAnotherMonthAsync(HttpClient client, StringBuilder report, List<string> failures)
    {
        var first = await AskAsync(client, failures, "tampilkan data absensi karyawan K-002 desember 2026", report);
        const string question = "bikin pie untuk november 2026 (after K-002, December)";
        var answer = await AskAsync(client, failures, "bikin pie untuk november 2026", report, first.ConversationId);
        var call = answer.Calls.FirstOrDefault(call => call.Name == AttendanceCountTool);
        Check(failures, question, call is not null && Is(call, "dari", "2026-11-01") && Is(call, "sampai", "2026-11-30"), "the chart is not for November");
        Check(failures, question, call is not null && (Is(call, "karyawan", "K-002") || call.Arguments.GetValueOrDefault("karyawan", "").Contains("Siti", StringComparison.OrdinalIgnoreCase)),
            "the chart is not about K-002");
        Check(failures, question, SaysNotFound(answer.Content), "does not say no data was found");
    }

    private static async Task FollowUpForAnotherDepartmentAsync(HttpClient client, StringBuilder report, List<string> failures)
    {
        var first = await AskAsync(client, failures, "Bagaimana absensi departemen Gudang pada 7 Desember 2026?", report);
        const string question = "kalau Produksi? (after Gudang, 7 December)";
        var answer = await AskAsync(client, failures, "kalau Produksi?", report, first.ConversationId);
        Check(failures, question, answer.Calls.Any(call => Is(call, "dept", "Produksi") && Is(call, "dari", "2026-12-07") && IsOneDay(call)),
            "no lookup of Produksi on 7 December");
        Check(failures, question, answer.Content.Contains("Budi", StringComparison.Ordinal), "misses Budi");
        Check(failures, question, !answer.Content.Contains("Agus", StringComparison.Ordinal), "names Agus from Gudang");
    }

    private static async Task NewQuestionAboutEveryoneAsync(HttpClient client, StringBuilder report, List<string> failures)
    {
        // "siapa" asks about everyone: carrying K-002 over would find nobody (Dewi took leave, not Siti). Two days, so
        // all records fit in what the model is shown (a whole month is cut at 40 of 84 records).
        var first = await AskAsync(client, failures, "tampilkan data absensi karyawan K-002 tanggal 1 sampai 5 desember 2026", report);
        const string question = "siapa yang cuti tanggal 10 sampai 11 Desember 2026? (after K-002)";
        var answer = await AskAsync(client, failures, "siapa yang cuti tanggal 10 sampai 11 Desember 2026?", report, first.ConversationId);
        Check(failures, question, answer.Calls.Count > 0 && answer.Calls.All(call => IsLeftOut(call, "karyawan")), "kept K-002 for a question about everyone");
        Check(failures, question, answer.Content.Contains("Dewi", StringComparison.Ordinal), "misses Dewi");
    }

    private static async Task ThanksAfterAQuestionAsync(HttpClient client, StringBuilder report, List<string> failures)
    {
        var first = await AskAsync(client, failures, "tampilkan data absensi karyawan K-002 tanggal 1 sampai 5 desember 2026", report);
        const string question = "terima kasih (after K-002)";
        var answer = await AskAsync(client, failures, "terima kasih", report, first.ConversationId, pickerShouldChoose: ChatSource);
        Check(failures, question, answer.Calls.Count == 0, "called a tool for thanks");
        Check(failures, question, !string.IsNullOrWhiteSpace(answer.Content), "gave no answer");
    }

    private static async Task AskWhichChartsExistAsync(HttpClient client, StringBuilder report, List<string> failures)
    {
        // The user's own wording. Measured before the help tool: "Maaf, saya tidak bisa mengetahui pilihan chart apa yang
        // tersedia", and with a rule to answer without a tool it still called cari_absensi or grafik_absensi, the tools then (4 of 4).
        // As the first message the picker should answer from Chat, which lists what can be asked (decision 7 of
        // docs/arsitektur/03-hasil-ukur.md ("Pemilih sumber jawaban")); after an attendance question it chooses Absensi.
        const string question = "ada pilihan chart apa aja?";
        var answer = await AskAsync(client, failures, question, report, pickerShouldChoose: ChatSource);
        if (answer.Source == ChatSource)
        {
            Check(failures, question, answer.Calls.Count == 0, "called a tool from Chat");
            Check(failures, question, PieWord().IsMatch(answer.Content) && BarWord().IsMatch(answer.Content), "does not mention the pie and bar charts");
            Check(failures, question, !OtherChartWord().IsMatch(answer.Content), "offers a chart the application cannot draw");
            return;
        }

        Check(failures, question, answer.Calls.Any(call => call.Name == HelpTool), "did not call the help tool");
        Check(failures, question, answer.Calls.All(call => call.Name == HelpTool), "asked the HR system for data");
        Check(failures, question, PieWord().IsMatch(answer.Content), "does not mention the pie chart");
        Check(failures, question, BarWord().IsMatch(answer.Content), "does not mention the bar chart");
        Check(failures, question, !CannotPhrases.Any(phrase => answer.Content.Contains(phrase, StringComparison.OrdinalIgnoreCase)), "says it cannot");
    }

    // --- Questions the earlier tools could not answer (scenarios B3, C3, C5 and A8 of the attendance design) ---

    private static async Task AskWhoWasLateMostOftenAsync(HttpClient client, StringBuilder report, List<string> failures)
    {
        // Budi was late twice (2 and 9 December), Andi once (15 December).
        const string question = "Siapa karyawan yang paling sering datang terlambat di bulan Desember 2026?";
        var answer = await AskAsync(client, failures, question, report);
        Check(failures, question, answer.Calls.Any(call => call.Succeeded && Is(call, "dari", "2026-12-01")), "no lookup of December");
        Check(failures, question, answer.Content.Contains("Budi", StringComparison.Ordinal), "misses Budi");
        Check(failures, question, TwoTimes().IsMatch(answer.Content) || Regex.IsMatch(answer.Content, @"\b2\b"), "does not say 2 times");
        CheckNoChart(failures, question, answer);
    }

    private static async Task AskForTheSharePresentPerDepartmentAsync(HttpClient client, StringBuilder report, List<string> failures)
    {
        // Days present of all days: Gudang 27 of 28 (96%), Produksi and Quality Control 26 of 28 (93%).
        const string question = "Berapa persen tingkat kehadiran masing-masing departemen selama Desember 2026?";
        var answer = await AskAsync(client, failures, question, report);
        var percents = Percent().Matches(answer.Content).Select(match => match.Groups[1].Value).ToList();
        Check(failures, question, percents.Contains("96") && percents.Contains("93"), "misses 96% and 93%");
        Check(failures, question, percents.All(percent => percent is "96" or "93"), $"percentages not from the data: {string.Join(", ", percents)}");
        Check(failures, question, Departments.All(department => answer.Content.Contains(department, StringComparison.Ordinal)), "misses a department");
        CheckNoChart(failures, question, answer);
    }

    private static async Task AskWhichWeekdayHadMostAbsencesAsync(HttpClient client, StringBuilder report, List<string> failures)
    {
        // Days not present fell on Thursdays (3 and 10 December) twice and on Fridays (4, 11 and 18 December) three times.
        const string question = "Pada bulan Desember 2026, di hari apa paling banyak karyawan yang tidak masuk?";
        var answer = await AskAsync(client, failures, question, report);
        Check(failures, question, answer.Calls.Any(call => call.Succeeded && call.RecordCount > 0), "no lookup that found days");
        Check(failures, question, answer.Content.Contains("Jumat", StringComparison.OrdinalIgnoreCase), "does not name Friday (Jumat)");
        CheckNoChart(failures, question, answer);
    }

    private static async Task AskForLateDaysOfAnEducationLevelAsync(HttpClient client, StringBuilder report, List<string> failures)
    {
        // Of the S1 graduates (Budi, Andi, Dewi), Budi was late twice and Andi once; the attendance is joined with the employee data.
        const string question = "Tampilkan absensi karyawan berpendidikan S1 yang terlambat selama Desember 2026";
        var answer = await AskAsync(client, failures, question, report);
        Check(failures, question, answer.Calls.Any(call => call.Succeeded && call.RecordCount == 3), "no lookup of the 3 late days");
        CheckNames(failures, question, answer, ["Budi", "Andi"], ["Siti", "Agus", "Rina"]);
        CheckNoChart(failures, question, answer);
    }

    private static async Task AskForEveryEmployeeAsync(HttpClient client, StringBuilder report, List<string> failures)
    {
        // The user's own wording. Measured before data_karyawan: qwen3:8b said it could not, and llama3.1:8b asked
        // cari_absensi for 353 days, which was refused.
        const string question = "saya mau data employeenya nik,nama";
        var answer = await AskAsync(client, failures, question, report, employees: true);
        // What counts is that all six were found: the API drops words of the request sent as karyawan ("nik,nama").
        Check(failures, question, answer.Calls.Any(call => call.Name == EmployeesTool && call.Succeeded && call.RecordCount == EmployeeNumbers.Length),
            "no lookup of every employee");
        Check(failures, question, answer.Calls.All(call => call.Name == EmployeesTool), "also called another tool");
        var missing = EmployeeNumbers.Where(number => !answer.Content.Contains(number, StringComparison.Ordinal)).ToList();
        Check(failures, question, missing.Count == 0, $"misses {string.Join(", ", missing)}");
        CheckNoChart(failures, question, answer);
    }

    private static async Task AskForADepartmentsEmployeesAsync(HttpClient client, StringBuilder report, List<string> failures)
    {
        const string question = "data karyawan departemen Gudang beserta lulusan, tanggal masuk dan alamatnya";
        var answer = await AskAsync(client, failures, question, report, employees: true);
        Check(failures, question, answer.Calls.Any(call => call.Name == EmployeesTool && Is(call, "dept", "Gudang")), "no lookup of Gudang's employees");
        Check(failures, question, answer.Content.Contains("Agus", StringComparison.Ordinal) && answer.Content.Contains("Rina", StringComparison.Ordinal),
            "misses Agus or Rina");
        Check(failures, question, !NotInGudang.Any(name => answer.Content.Contains(name, StringComparison.Ordinal)), "lists an employee of another department");
        Check(failures, question,
            answer.Content.Contains("SMKN 1 Cikarang", StringComparison.Ordinal) && answer.Content.Contains("Universitas Gadjah Mada", StringComparison.Ordinal),
            "misses where they studied");
        Check(failures, question, answer.Content.Contains("2015", StringComparison.Ordinal) && answer.Content.Contains("2022", StringComparison.Ordinal),
            "misses when they joined (2015, 2022)");
        Check(failures, question, answer.Content.Contains("Flamboyan", StringComparison.Ordinal) && answer.Content.Contains("Cempaka", StringComparison.Ordinal),
            "misses their addresses");
        CheckNoChart(failures, question, answer);
    }

    private static async Task AskForEmployeesPerYearOfServiceAsync(HttpClient client, StringBuilder report, List<string> failures)
    {
        // The user's own wording. Measured before masa_kerja_karyawan: "Tidak, saya tidak dapat membuat summary".
        const string question = "bisa bikin summary jumlah karyawan bedasarkan masa kerja misalnya 1 tahun, 2 tahun berapa byk";
        var answer = await AskAsync(client, failures, question, report, employees: true);
        Check(failures, question, answer.Calls.Any(call => call.Name == CountTool && call.Succeeded && call.RecordCount == EmployeeNumbers.Length),
            "no count of every employee per year of service");
        var missing = YearsServed.Where(years => !answer.Content.Contains($"{years} tahun", StringComparison.Ordinal)).ToList();
        Check(failures, question, missing.Count == 0, $"misses the years {string.Join(", ", missing)}");
        Check(failures, question, !CannotPhrases.Any(phrase => answer.Content.Contains(phrase, StringComparison.OrdinalIgnoreCase)), "says it cannot");
        CheckNoChart(failures, question, answer);
    }

    private static async Task AskForAChartOfEmployeesPerYearOfServiceAsync(HttpClient client, StringBuilder report, List<string> failures)
    {
        const string question = "buatkan diagram batang jumlah pegawai per lama kerja";
        var answer = await AskAsync(client, failures, question, report, employees: true);
        var chart = answer.Calls.Select(call => call.Chart).LastOrDefault(drawn => drawn is not null);
        Check(failures, question, answer.Calls.Any(call => call.Name == CountTool), "did not count employees per year of service");
        Check(failures, question, chart?.Kind == "bar", "no bar chart");
        Check(failures, question, chart?.Categories.Count == 12 && chart.Series.Count == 1 && chart.Series[0].Sum() == EmployeeNumbers.Length,
            "bars are not the 6 employees over 0 to 11 years");
        Check(failures, question, !CannotShowPhrases.Any(phrase => answer.Content.Contains(phrase, StringComparison.OrdinalIgnoreCase)), "says it cannot show the chart");
    }

    private static async Task AskWhoHasABirthdayThisMonthAsync(HttpClient client, StringBuilder report, List<string> failures)
    {
        // Asked in December 2026: Dewi Kartika (18th, turns 30), Budi Santoso (19th, 38) and Rina Marlina (27th, 28).
        const string question = "siapa karyawan yng ulang tahun bulan ini";
        var answer = await AskAsync(client, failures, question, report, employees: true);
        Check(failures, question, answer.Calls.Any(call => call.Name == EmployeesTool && call.Arguments.ContainsKey("ulang_tahun") && call.Succeeded && call.RecordCount == 3),
            "no birthday lookup of this month");
        CheckNames(failures, question, answer, ["Dewi", "Budi", "Rina"], ["Siti", "Andi", "Agus"]);
    }

    private static async Task AskForAChartPerAsync(
        HttpClient client, StringBuilder report, List<string> failures, string question, string per, string[] categories)
    {
        // The user's own wording. Measured with one chart tool per length of service: both were drawn per masa kerja (4 of 4).
        var answer = await AskAsync(client, failures, question, report, employees: true);
        var chart = answer.Calls.Select(call => call.Chart).LastOrDefault(drawn => drawn is not null);
        Check(failures, question, answer.Calls.Any(call => call.Name == CountTool && call.Arguments.TryGetValue("per", out var value) && value.Contains(per, StringComparison.OrdinalIgnoreCase)),
            $"did not count per {per}");
        Check(failures, question, chart is not null && chart.Categories.SequenceEqual(categories), $"no chart of {string.Join(", ", categories)}");
        Check(failures, question, !CannotShowPhrases.Any(phrase => answer.Content.Contains(phrase, StringComparison.OrdinalIgnoreCase)), "says it cannot show the chart");
    }

    private static async Task AskForTheAverageAgePerDepartmentAsync(HttpClient client, StringBuilder report, List<string> failures)
    {
        // On 18 December 2026: Gudang 40,5, Produksi 34 (Budi turns 38 on the 19th), Quality Control 38,5.
        const string question = "rata-rata umur karyawan per departemen";
        var answer = await AskAsync(client, failures, question, report, employees: true);
        Check(failures, question, answer.Calls.Any(call => call.Name == CountTool && call.Succeeded && call.Arguments.TryGetValue("per", out var per) && per.Contains("dept", StringComparison.OrdinalIgnoreCase)),
            "no count per department");
        var missing = AgeAveragesPerDepartment.Where(average => !answer.Content.Contains(average, StringComparison.Ordinal)).ToList();
        Check(failures, question, missing.Count == 0, $"misses the averages {string.Join(", ", missing)}");
    }

    private static async Task AskWhoServedLongestAsync(HttpClient client, StringBuilder report, List<string> failures)
    {
        const string question = "siapa yang paling lama bekerja?";
        var answer = await AskAsync(client, failures, question, report, employees: true);
        Check(failures, question, answer.Calls.Any(call => call.Succeeded && (call.Arguments.ContainsKey("urut") || call.Arguments.ContainsKey("hitung"))), "did not sort or compare");
        Check(failures, question, answer.Content.Contains("Agus", StringComparison.Ordinal) && answer.Content.Contains("11", StringComparison.Ordinal), "misses Agus, 11 years");
    }

    private static async Task AskForTwoFiltersAsync(HttpClient client, StringBuilder report, List<string> failures)
    {
        const string question = "karyawan lulusan S1 yang tinggal di Bekasi";
        var answer = await AskAsync(client, failures, question, report, employees: true);
        Check(failures, question, answer.Calls.Any(call => call.Name == EmployeesTool && call.Succeeded && call.RecordCount == 2), "no lookup of the 2 with S1 in Bekasi");
        CheckNames(failures, question, answer, ["Budi", "Andi"], ["Siti", "Dewi", "Agus", "Rina"]);
    }

    private static async Task AskForEveryoneOutsideADepartmentAsync(HttpClient client, StringBuilder report, List<string> failures)
    {
        const string question = "siapa saja karyawan selain Produksi?";
        var answer = await AskAsync(client, failures, question, report, employees: true);
        Check(failures, question, answer.Calls.Any(call => call.Name == EmployeesTool && call.Succeeded && call.RecordCount == 4), "no lookup of the 4 outside Produksi");
        CheckNames(failures, question, answer, ["Andi", "Dewi", "Agus", "Rina"], ["Budi", "Siti"]);
    }

    private static async Task AskForEmployeesOfACityAsync(HttpClient client, StringBuilder report, List<string> failures)
    {
        const string question = "karyawan yang tinggal di kota Bekasi siapa saja?";
        var answer = await AskAsync(client, failures, question, report, employees: true);
        Check(failures, question, answer.Calls.Any(call => call.Name == EmployeesTool && call.Succeeded && call.RecordCount == 3), "no lookup of the 3 in Bekasi");
        CheckNames(failures, question, answer, ["Budi", "Andi", "Rina"], ["Siti", "Dewi", "Agus"]);
    }

    private static async Task AskForEmployeesOfAnEducationLevelAsync(HttpClient client, StringBuilder report, List<string> failures)
    {
        const string question = "siapa saja pegawai yang pendidikannya D3?";
        var answer = await AskAsync(client, failures, question, report, employees: true);
        Check(failures, question, answer.Calls.Any(call => call.Name == EmployeesTool && call.Succeeded && call.RecordCount == 2), "no lookup of the 2 with D3");
        CheckNames(failures, question, answer, ["Siti", "Rina"], ["Budi", "Andi", "Dewi", "Agus"]);
    }

    private static async Task AskForEmployeesOverAnAgeAsync(HttpClient client, StringBuilder report, List<string> failures)
    {
        // The user's own wording. Only Agus Setiawan (born 1972-09-30, 54) is over 50.
        const string question = "karyawan yng umurnya diatas 50";
        var answer = await AskAsync(client, failures, question, report, employees: true);
        Check(failures, question, answer.Calls.Any(call => call.Name == EmployeesTool && call.Succeeded && call.RecordCount == 1), "no lookup of the 1 over 50");
        CheckNames(failures, question, answer, ["Agus"], ["Budi", "Siti", "Andi", "Dewi", "Rina"]);
    }

    private static async Task AskForEmployeesWithMoreYearsOfServiceAsync(HttpClient client, StringBuilder report, List<string> failures)
    {
        // The user's own wording. Everyone has worked 4 to 11 whole years.
        const string question = "siapa karyawan yng kerja sudah lebih 2 tahun";
        var answer = await AskAsync(client, failures, question, report, employees: true);
        Check(failures, question, answer.Calls.Any(call => call.Name is EmployeesTool or CountTool && call.Succeeded && call.RecordCount == EmployeeNumbers.Length),
            "no lookup of all 6");
        CheckNames(failures, question, answer, ["Budi", "Siti", "Andi", "Dewi", "Agus", "Rina"], []);
    }

    private static void CheckNames(List<string> failures, string question, Answer answer, string[] expected, string[] others)
    {
        var missing = expected.Where(name => !answer.Content.Contains(name, StringComparison.Ordinal)).ToList();
        Check(failures, question, missing.Count == 0, $"misses {string.Join(", ", missing)}");
        var extra = others.Where(name => answer.Content.Contains(name, StringComparison.Ordinal)).ToList();
        Check(failures, question, extra.Count == 0, $"also names {string.Join(", ", extra)}");
    }

    // --- Helpers ---

    /// <param name="employees">A question about employees (answer source Karyawan) instead of attendance (Absensi).</param>
    /// <param name="pickerShouldChoose">
    /// The answer source the picker should choose when it chooses (<see cref="QualityTestModel.PickerChoosesSource"/>),
    /// if not the one the question is about: Chat for small talk.
    /// </param>
    private static async Task<Answer> AskAsync(
        HttpClient client, List<string> failures, string question, StringBuilder report, Guid? conversationId = null, bool employees = false,
        string? pickerShouldChoose = null)
    {
        var about = AnswerSourceNames.Of(employees ? AnswerSource.Employees : AnswerSource.Attendance);
        var timer = Stopwatch.StartNew();
        using var response = await client.PostAsJsonAsync(
            "/api/chat", new { conversationId, message = question, source = QualityTestModel.SourceFor(about) }, Ct);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var events = Sse.Parse(await response.Content.ReadAsStringAsync(Ct));
        var chosen = events.FirstOrDefault(sse => sse.Name == "source")?.Data;
        var source = chosen?.GetProperty("source").GetString();
        if (QualityTestModel.WrongSource(question, source, pickerShouldChoose ?? about) is { } wrongSource)
        {
            failures.Add(wrongSource);
        }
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
        return new Answer(content, calls, conversation, source);
    }

    /// <summary>The chart of the reply, or null when the model asked for none (or it drew nothing).</summary>
    private static Chart? ChartOf(Answer answer) =>
        answer.Calls.FirstOrDefault(call => call.Chart is not null)?.Chart;

    private static void CheckChartAnswer(List<string> failures, string question, Answer answer) =>
        Check(failures, question, !CannotShowPhrases.Any(phrase => answer.Content.Contains(phrase, StringComparison.OrdinalIgnoreCase)),
            "says it cannot show the chart that is shown");

    private static void CheckNoChart(List<string> failures, string question, Answer answer) =>
        Check(failures, question, answer.Calls.All(call => call.Chart is null), "drew a chart nobody asked for");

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

    private static void Check(List<string> failures, string question, bool passed, string problem)
    {
        if (!passed)
        {
            failures.Add($"- {question}: {problem}");
        }
    }

    internal static async Task SkipUnlessHrApiRunsAsync()
    {
        using var client = new HttpClient { BaseAddress = new Uri(HrApiUrl), Timeout = TimeSpan.FromSeconds(2) };
        try
        {
            using var response = await client.GetAsync("api/employees", Ct);
        }
        catch (Exception exception) when (exception is HttpRequestException or TaskCanceledException)
        {
            Assert.Skip("The dummy HR API is not running. Start it with: dotnet run --project simulators/HrSimulator/src/HrSimulator");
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

    [GeneratedRegex(@"\b(line\s*chart|grafik garis|diagram garis|histogram|timeline|scatter)\b", RegexOptions.IgnoreCase)]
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

    private sealed record Call(string Name, IReadOnlyDictionary<string, string> Arguments, bool Succeeded, int RecordCount, Chart? Chart);

    private sealed record Chart(string Kind, IReadOnlyList<string> Categories, IReadOnlyList<int[]> Series);

    /// <param name="Source">The answer source of the reply ("attendance", "chat", ...), from the "source" event.</param>
    private sealed record Answer(string Content, IReadOnlyList<Call> Calls, Guid ConversationId, string? Source);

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
    internal sealed class FixedClock(DateTimeOffset now) : TimeProvider
    {
        public override TimeZoneInfo LocalTimeZone => TimeZoneInfo.Utc;

        public override DateTimeOffset GetUtcNow() => now;
    }
}
