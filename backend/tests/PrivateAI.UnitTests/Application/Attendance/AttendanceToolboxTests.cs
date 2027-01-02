using PrivateAI.SharedKernel.Charts;
using PrivateAI.SharedKernel.Tools;
using PrivateAI.Sources.Connectors;
using PrivateAI.Sources.Connectors.Rest;
using Staff = PrivateAI.UnitTests.Application.Attendance.Employees;

namespace PrivateAI.UnitTests.Application.Attendance;

/// <summary>
/// The attendance tools the model may call when the user picks the answer source "Absensi", over the dummy HR
/// system's December (<see cref="DummyAttendance"/>) on Sunday 20 December 2026: the scenarios A–G of
/// docs/arsitektur/03-hasil-ukur.md ("Query absensi") as the model sends them. The toolbox reads the period and the
/// arguments, gets whole months from the daily cache, and the query engine filters, counts and draws; what each kind of
/// question returns is tested in <see cref="AttendanceFieldsTests"/>.
/// </summary>
public sealed class AttendanceToolboxTests
{
    // Midday UTC, so the local date is 2026-12-20 in every time zone from UTC-11 to UTC+11.
    private static readonly DateTimeOffset Sunday = new(2026, 12, 20, 12, 0, 0, TimeSpan.Zero);

    private static readonly DateOnly Today = new(2026, 12, 20);

    private readonly FakeAttendanceFeed _hr = new();
    private readonly FakeEmployeeFeed _employees = new();
    private readonly FixedTimeProvider _clock = new(Sunday);
    private RestConnectorDefinition _definition = AttendanceFile.Definition;
    private RestToolbox? _toolbox;

    public AttendanceToolboxTests()
    {
        _hr.Records.AddRange(DummyAttendance.Records);
        _hr.Summary.AddRange(DummyAttendance.Summary);
        _employees.Employees.AddRange(Staff.All);
    }

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private RestToolbox Toolbox => _toolbox ??= AttendanceTools.Create(_hr, _employees, _clock, _definition);

    // --- What the model is offered ---

    [Fact]
    public void Two_attendance_tools_and_a_help_tool_are_offered_and_only_the_period_is_required()
    {
        var tools = Toolbox.Tools;

        Assert.Equal([AttendanceTools.DataTool, AttendanceTools.CountTool, AttendanceTools.HelpTool], tools.Select(tool => tool.Name));
        string[] filters = ["karyawan", "dept", "status", "terlambat", "tanpa_absen_pulang", "hari", "pendidikan", "kota", "umur"];
        Assert.Equal(["dari", "sampai", .. filters, "urut", "teratas"], tools[0].Parameters.Select(parameter => parameter.Name));
        Assert.Equal(["dari", "sampai", "per", "hitung", "urut", "teratas", "jenis", .. filters], tools[1].Parameters.Select(parameter => parameter.Name));
        Assert.Empty(tools[2].Parameters);
        Assert.All(tools.SelectMany(tool => tool.Parameters), parameter => Assert.Equal(parameter.Name is "dari" or "sampai", parameter.Required));
    }

    [Fact]
    public void Parameter_descriptions_give_no_sample_values_the_model_could_copy()
    {
        Assert.All(Toolbox.Tools.SelectMany(tool => tool.Parameters), parameter => Assert.DoesNotMatch(@"\d|e\.g\.", parameter.Description));
    }

    [Fact]
    public void Room_is_kept_for_every_record_the_model_may_be_shown()
    {
        var fewer = Toolbox.ReservedTokens;
        var limits = _definition.Catalog.Limits;

        Assert.True(AttendanceTools.Create(_hr, _employees, _clock, With(limits with { Rows = limits.Rows * 2 })).ReservedTokens > fewer);
    }

    [Theory]
    [InlineData("\"absensi nik K-001 tanggal 2 des 2026\" -> data_absensi(karyawan=\"K-001\", dari=\"2026-12-02\", sampai=\"2026-12-02\")")]
    [InlineData("\"siapa yang sakit minggu lalu?\" -> data_absensi(dari=\"2026-12-07\", sampai=\"2026-12-13\", status=\"sakit\")")]
    [InlineData("\"siapa yang cuti minggu pertama bulan ini?\" -> data_absensi(dari=\"2026-12-01\", sampai=\"2026-12-07\", status=\"cuti\")")]
    // Measured with llama3.1:8b: "… karyawan berpendidikan S1 yang terlambat …" was sent as karyawan="berpendidikan S1" (2 of 2).
    [InlineData("\"siapa karyawan lulusan SMA yang tidak hadir minggu lalu?\" -> data_absensi(dari=\"2026-12-07\", sampai=\"2026-12-13\", pendidikan=\"SMA\", status=\"tidak hadir\")")]
    // Measured with llama3.1:8b: "Kemarin siapa yang cuti?" was looked up for today (1 of 2).
    [InlineData("\"siapa yang sakit kemarin?\" -> data_absensi(dari=\"2026-12-19\", sampai=\"2026-12-19\", status=\"sakit\")")]
    [InlineData("\"siapa saja yang tidak masuk di bagian produksi bulan ini?\" -> data_absensi(dept=\"produksi\", dari=\"2026-12-01\", sampai=\"2026-12-31\", status=\"tidak hadir\")")]
    [InlineData("\"siapa yang paling sering terlambat bulan ini?\" -> jumlah_absensi(dari=\"2026-12-01\", sampai=\"2026-12-31\", per=\"karyawan\", hitung=\"jumlah terlambat\", urut=\"terbanyak\", teratas=\"1\")")]
    [InlineData("\"persen kehadiran per departemen bulan lalu\" -> jumlah_absensi(dari=\"2026-11-01\", sampai=\"2026-11-30\", per=\"dept\", hitung=\"persen hadir\")")]
    // Measured with llama3.1:8b: "di hari apa paling banyak karyawan yang tidak masuk?" was counted per tanggal (2 of 2).
    [InlineData("\"hari apa paling sering ada yang sakit bulan lalu?\" -> jumlah_absensi(dari=\"2026-11-01\", sampai=\"2026-11-30\", per=\"hari\", status=\"sakit\", urut=\"terbanyak\", teratas=\"1\")")]
    [InlineData("\"tampilkan grafik lingkaran status kehadiran bulan ini\" -> jumlah_absensi(dari=\"2026-12-01\", sampai=\"2026-12-31\", per=\"status\", jenis=\"pie\")")]
    [InlineData("\"diagram batang absensi tiap pegawai minggu lalu\" -> jumlah_absensi(dari=\"2026-12-07\", sampai=\"2026-12-13\", per=\"karyawan\", jenis=\"bar\")")]
    [InlineData("\"grafik apa saja yang bisa kamu buat?\" -> bantuan_absensi()")]
    public void The_model_is_shown_how_to_ask_by_example_with_dates_worked_out_from_today(string example) =>
        Assert.Contains(example, Toolbox.Instructions(Today), StringComparison.Ordinal);

    [Fact]
    public void The_rules_name_today_the_period_the_status_and_greetings()
    {
        var instructions = Toolbox.Instructions(Today);

        Assert.Contains("Today is 2026-12-20 (Sunday)", instructions, StringComparison.Ordinal);
        Assert.Contains("Every call needs dari and sampai", instructions, StringComparison.Ordinal);
        // Measured after the chart tool was added: "minggu pertama Desember" was sometimes sent as 2026-11-27 to 2026-12-04.
        Assert.Contains("The first week of a month (minggu pertama) is day 1 to day 7 of that month", instructions, StringComparison.Ordinal);
        Assert.Contains("A status the user asks about (hadir, sakit, cuti, tidak hadir) goes in status, never in dept", instructions, StringComparison.Ordinal);
        Assert.Contains("leading zeros", instructions, StringComparison.Ordinal);
        // Measured: "ada pilihan chart apa aja?" needs a tool, as llama3.1:8b calls one anyway (4 of 4).
        Assert.Contains($"which charts you can make, call {AttendanceTools.HelpTool}", instructions, StringComparison.Ordinal);
        // Measured after follow-ups were rewritten: "terima kasih" alone called bantuan_absensi (1 of 2).
        Assert.Contains("(a greeting or thanks, for example), reply briefly without calling a tool", instructions, StringComparison.Ordinal);
        Assert.DoesNotContain("data_karyawan", instructions, StringComparison.Ordinal);
    }

    [Fact]
    public void The_rules_tell_a_split_by_status_and_by_day_of_the_week()
    {
        var instructions = Toolbox.Instructions(Today);

        // Measured with llama3.1:8b: "pie chart karyawan … berdasarkan status absensi" was split per karyawan (2 of 2).
        Assert.Contains("A count or chart by status is per=\"status\", with status left out", instructions, StringComparison.Ordinal);
        // Measured with llama3.1:8b (2 of 2): the words quoted in the rule were copied into status="berdasarkan status".
        Assert.DoesNotContain("berdasarkan", instructions, StringComparison.Ordinal);
        Assert.Contains("\"hari apa\" asks for the day of the week: per=\"hari\"", instructions, StringComparison.Ordinal);
        Assert.Contains("Education, city and age go in pendidikan, kota and umur, never in karyawan", instructions, StringComparison.Ordinal);
    }

    [Fact]
    public async Task The_day_of_the_week_with_the_most_absences_is_counted_by_the_code()
    {
        var result = await CountAsync(("per", "hari"), ("status", "tidak hadir"), ("urut", "terbanyak"), ("teratas", "1"), ("dari", "2026-12-01"), ("sampai", "2026-12-31"));

        Assert.Contains("- Jumat: 3 hari", result.Content, StringComparison.Ordinal);
    }

    // --- A. Days ---

    [Fact]
    public async Task A1_one_employee_on_one_day_is_listed_from_the_months_copy_without_employee_details()
    {
        var result = await DataAsync(("karyawan", "K-001"), ("dari", "2026-12-02"), ("sampai", "2026-12-02"));

        Assert.True(result.Succeeded);
        Assert.Equal(1, result.RecordCount);
        Assert.Null(result.Chart);
        Assert.Contains("- 2026-12-02: Budi Santoso (K-001, Produksi) Hadir, terlambat; masuk 08:25, pulang 17:20", result.Content, StringComparison.Ordinal);
        Assert.Equal([(new DateOnly(2026, 12, 1), new DateOnly(2026, 12, 31))], _hr.Fetches);
        Assert.Equal(0, _employees.Fetches);
    }

    [Fact]
    public async Task A3_the_days_absent_in_a_department()
    {
        var result = await DataAsync(("dept", "gudang"), ("status", "tidak hadir"), ("dari", "2026-12-01"), ("sampai", "2026-12-31"));

        Assert.Equal(1, result.RecordCount);
        Assert.Contains("- 2026-12-18: Rina Marlina (K-006, Gudang) Cuti", result.Content, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A5_who_was_late_this_week()
    {
        var result = await DataAsync(("terlambat", "ya"), ("dari", "2026-12-14"), ("sampai", "2026-12-20"));

        Assert.Equal(1, result.RecordCount);
        Assert.Contains("- 2026-12-15: Andi Wijaya (K-003, Quality Control) Hadir, terlambat; masuk 08:40", result.Content, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A8_the_employees_details_are_joined_only_when_the_question_uses_them()
    {
        var result = await DataAsync(("pendidikan", "S1"), ("terlambat", "ya"), ("dari", "2026-12-01"), ("sampai", "2026-12-31"));

        Assert.Equal(3, result.RecordCount);
        Assert.Equal(1, _employees.Fetches);
    }

    [Fact]
    public async Task A9_a_long_list_is_cut_and_the_model_is_told_to_narrow_the_question()
    {
        var result = await DataAsync(("dari", "2026-12-01"), ("sampai", "2026-12-31"));

        Assert.Equal(84, result.RecordCount);
        Assert.Contains("Only the first 40 of 84 attendance records are listed; ask the user to narrow the question.", result.Content, StringComparison.Ordinal);

        // The table has all of them.
        var nextToTable = Toolbox.AnswerInstructions(Today, [result]);
        Assert.Contains("Only the first 40 of 84 attendance records are listed.", nextToTable, StringComparison.Ordinal);
        Assert.Contains("Counted over all 84 rows: ", nextToTable, StringComparison.Ordinal);
        Assert.DoesNotContain("narrow the question", nextToTable, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("unknown")]
    [InlineData("Semua")]
    [InlineData("-")]
    [InlineData("N/A")]
    [InlineData("  ")]
    [InlineData("karyawan")] // the parameter's own name: measured with llama3.1:8b
    [InlineData("Dept")]
    [InlineData("nik")]
    [InlineData("nama")]
    [InlineData("departemen")] // measured: "diagram batang per departemen" -> dept="departemen" besides per="dept"
    [InlineData("per-departemen")] // measured: "per status kehadiran perdepartment" -> dept="per-departemen"
    [InlineData("per departemen")]
    [InlineData("perdepartment")]
    [InlineData("per karyawan")]
    [InlineData("berdasarkan departemen")]
    [InlineData("pegawai")]
    public async Task Placeholder_values_the_model_makes_up_are_ignored(string placeholder)
    {
        var asEmployee = await DataAsync(("karyawan", placeholder), ("dari", "2026-12-02"));
        var asDepartment = await DataAsync(("dept", placeholder), ("dari", "2026-12-02"));

        Assert.Equal((6, 6), (asEmployee.RecordCount, asDepartment.RecordCount));
    }

    [Theory]
    [InlineData("nik", "K-001")]
    [InlineData("nama", "Budi")]
    public async Task Older_argument_names_nik_and_nama_still_work(string name, string value) =>
        Assert.Equal(1, (await DataAsync((name, value), ("dari", "2026-12-02"))).RecordCount);

    [Fact]
    public async Task An_employee_that_is_just_the_department_again_is_ignored()
    {
        var result = await DataAsync(("karyawan", "Gudang"), ("dept", "Gudang"), ("dari", "2026-12-02"));

        Assert.Equal(2, result.RecordCount);
    }

    [Fact]
    public async Task F5_a_department_that_does_not_exist_is_named_with_the_departments_there_are()
    {
        var result = await DataAsync(("dept", "Keuangan"), ("dari", "2026-12-01"), ("sampai", "2026-12-31"));

        Assert.True(result.Succeeded);
        Assert.Contains("There is no departemen 'Keuangan'. The departemen values in the data are: Gudang, Produksi, Quality Control.", result.Content, StringComparison.Ordinal);
    }

    [Fact]
    public async Task F6_late_given_as_a_status_is_read_as_the_late_days_and_the_model_is_told()
    {
        var result = await DataAsync(("status", "terlambat"), ("dari", "2026-12-01"), ("sampai", "2026-12-31"));

        Assert.Equal(3, result.RecordCount);
        Assert.Contains("'terlambat' is not a status; it was read as terlambat.", result.Content, StringComparison.Ordinal);
    }

    /// <summary>Measured for the employees with llama3.1:8b: the model writes "bukan" for a question that leaves nothing out.</summary>
    [Theory]
    [InlineData("absensi Gudang tanggal 2 Desember 2026", 2)]
    [InlineData("absensi selain Gudang tanggal 2 Desember 2026", 4)]
    public async Task A_department_is_only_left_out_when_the_question_does_so(string question, int records)
    {
        var call = new ChatToolCall(AttendanceTools.DataTool, new Dictionary<string, string>
        {
            ["dept"] = "bukan Gudang", ["dari"] = "2026-12-02", ["sampai"] = "2026-12-02",
        });

        var result = await Toolbox.RunAsync(call, new AskedQuestion(question, new DateOnly(2026, 12, 20)), Ct);

        Assert.Equal(records, result.RecordCount);
    }

    [Fact]
    public async Task G2_nobody_late_in_a_department_is_an_answer_and_not_missing_data()
    {
        var result = await DataAsync(("dept", "Gudang"), ("terlambat", "ya"), ("dari", "2026-12-01"), ("sampai", "2026-12-31"));

        Assert.True(result.Succeeded);
        Assert.Equal(0, result.RecordCount);
        Assert.Contains("The HR system has 84 attendance records from 2026-12-01 to 2026-12-31, and none matches the question: that is the answer, not missing data.",
            result.Content, StringComparison.Ordinal);
    }

    // --- The period ---

    [Theory]
    [InlineData("2026-12-01", "2026-12-31")]
    [InlineData("Desember 2026", null)]
    [InlineData("bulan ini", null)]
    [InlineData(null, "Desember")]
    [InlineData("2026-12-01 sampai 2026-12-31", null)]
    [InlineData("2026-12-31", "2026-12-01")] // the wrong way round
    public async Task The_period_is_dates_or_words_and_one_alone_is_its_whole_period(string? from, string? to)
    {
        var result = await DataAsync(("dari", from ?? string.Empty), ("sampai", to ?? string.Empty));

        Assert.Equal(84, result.RecordCount);
    }

    [Fact]
    public async Task One_date_alone_is_that_single_day() =>
        Assert.Equal(6, (await DataAsync(("sampai", "2026-12-02"))).RecordCount);

    [Fact]
    public async Task A_month_without_a_year_is_the_last_one_there_was()
    {
        await DataAsync(("dari", "Januari"));

        Assert.Equal([(new DateOnly(2026, 1, 1), new DateOnly(2026, 1, 31))], _hr.Fetches);
    }

    [Theory]
    [InlineData("31 nov 2026")]
    [InlineData("12/01/2026")]
    [InlineData("2026-02-30")]
    public async Task A_date_that_cannot_be_read_is_refused_with_the_format_before_asking_the_hr_system(string date)
    {
        var result = await DataAsync(("dari", date));

        Assert.False(result.Succeeded);
        Assert.Contains("'dari' must be a date written as yyyy-MM-dd", result.Content, StringComparison.Ordinal);
        Assert.Empty(_hr.Fetches);
    }

    [Fact]
    public async Task E10_without_a_period_the_model_is_told_to_ask_for_one()
    {
        var result = await CountAsync(("per", "karyawan"), ("hitung", "jumlah terlambat"));

        Assert.False(result.Succeeded);
        Assert.Contains("Give the period: 'dari' and 'sampai'", result.Content, StringComparison.Ordinal);
        Assert.Contains("Ask the user for the period; do not guess.", result.Content, StringComparison.Ordinal);
        Assert.Empty(_hr.Fetches);
    }

    [Fact]
    public async Task E1_a_month_without_attendance_says_so_and_draws_nothing()
    {
        var result = await CountAsync(("karyawan", "K-002"), ("per", "status"), ("jenis", "pie"), ("dari", "2026-11-01"), ("sampai", "2026-11-30"));

        Assert.True(result.Succeeded);
        Assert.Null(result.Chart);
        Assert.Contains("The HR system has no attendance from 2026-11-01 to 2026-11-30.", result.Content, StringComparison.Ordinal);
    }

    [Fact]
    public async Task E9_today_is_not_complete_yet_and_the_model_is_told_through_which_day_it_is()
    {
        var result = await DataAsync(("terlambat", "ya"), ("dari", "2026-12-20"), ("sampai", "2026-12-20"));

        Assert.Contains("Attendance is complete through 2026-12-19: the days after it are not complete yet", result.Content, StringComparison.Ordinal);
        Assert.Contains("The HR system has no attendance from 2026-12-20 to 2026-12-20.", result.Content, StringComparison.Ordinal);
    }

    [Fact]
    public async Task E11_more_than_the_longest_period_is_refused_before_asking_the_hr_system()
    {
        var result = await CountAsync(("per", "dept"), ("dari", "2024-01-01"), ("sampai", "2026-12-31"));

        Assert.False(result.Succeeded);
        Assert.Contains("From 2024-01-01 to 2026-12-31 is 36 months; ask for at most 24 months.", result.Content, StringComparison.Ordinal);
        Assert.Empty(_hr.Fetches);
        Assert.Empty(_hr.SummaryFetches);
    }

    // --- B, C, D. Counts and charts ---

    [Fact]
    public async Task B3_the_employee_late_most_often()
    {
        var result = await CountAsync(("per", "karyawan"), ("hitung", "jumlah terlambat"), ("urut", "terbanyak"), ("teratas", "1"), ("dari", "2026-12-01"), ("sampai", "2026-12-31"));

        Assert.Contains("- Budi Santoso (K-001): 2 of 14 hari terlambat", result.Content, StringComparison.Ordinal);
        Assert.Contains("Sorted from the most; only the first of 6 is listed", result.Content, StringComparison.Ordinal);
    }

    [Fact]
    public async Task C3_the_share_of_days_present_per_department()
    {
        var result = await CountAsync(("per", "dept"), ("hitung", "persen hadir"), ("dari", "2026-12-01"), ("sampai", "2026-12-31"));

        Assert.Contains("- Gudang: 96% hadir (27 of 28 hari)", result.Content, StringComparison.Ordinal);
        Assert.Contains("- Produksi: 93% hadir (26 of 28 hari)", result.Content, StringComparison.Ordinal);
    }

    [Fact]
    public async Task D1_a_pie_of_the_statuses_is_drawn_for_the_user()
    {
        var result = await CountAsync(("per", "status"), ("jenis", "pie"), ("dari", "2026-12-01"), ("sampai", "2026-12-31"));

        var chart = result.Chart!;
        Assert.Equal((ChartKind.Pie, "Jumlah hari per status"), (chart.Kind, chart.Title));
        Assert.Contains("\"Jumlah hari per status (tanggal from 2026-12-01 to 2026-12-31)\"", result.Content, StringComparison.Ordinal);
        Assert.Equal([79, 2, 3], Assert.Single(chart.Series).Values);
        Assert.Equal(84, result.RecordCount);
        Assert.Contains("- Hadir: 79 hari (94%)", result.Content, StringComparison.Ordinal);
    }

    [Fact]
    public async Task G8_a_pie_per_employee_is_drawn_per_status_and_the_answer_round_explains_it()
    {
        var result = await CountAsync(("per", "karyawan"), ("jenis", "pie"), ("dari", "2026-12-01"), ("sampai", "2026-12-31"));

        Assert.Equal(["Hadir", "Sakit", "Cuti"], result.Chart!.Categories);
        Assert.Contains(AttendanceTools.SplitByStatusNote, result.Content, StringComparison.Ordinal);
        var instructions = Toolbox.AnswerInstructions(Today, [result]);
        Assert.Contains("split by status instead", instructions, StringComparison.Ordinal);
        Assert.Contains("Pie chart hanya bisa dibagi per status atau per departemen", instructions, StringComparison.Ordinal);
    }

    [Fact]
    public async Task G9_bars_per_employee_are_stacked_per_status()
    {
        var result = await CountAsync(("per", "karyawan"), ("jenis", "bar"), ("dari", "2026-12-14"), ("sampai", "2026-12-20"));

        var chart = result.Chart!;
        Assert.Equal(ChartKind.Bar, chart.Kind);
        Assert.Equal(["Hadir", "Cuti"], chart.Series.Select(series => series.Name));
        Assert.Equal([0, 0, 0, 0, 0, 1], chart.Series[1].Values);
    }

    [Fact]
    public async Task A_chart_with_too_many_bars_is_refused_and_the_model_is_told_to_narrow_the_question()
    {
        _definition = With(_definition.Catalog.Limits with { ChartCategories = 5 });

        var result = await CountAsync(("per", "tanggal"), ("jenis", "bar"), ("dari", "2026-12-01"), ("sampai", "2026-12-31"));

        Assert.Null(result.Chart);
        Assert.Contains("No chart was drawn: it would need 14 bars, more than 5; ask the user to narrow the question.", result.Content, StringComparison.Ordinal);
    }

    // --- E. Long periods, from the HR system's counts ---

    [Fact]
    public async Task E3_a_year_is_counted_from_the_hr_systems_monthly_counts()
    {
        var result = await CountAsync(("per", "dept"), ("status", "tidak hadir"), ("dari", "2026-01-01"), ("sampai", "2026-12-31"));

        Assert.True(result.Succeeded);
        Assert.Contains("Counted from the HR system's days per month, department and status, for the whole months 2026-01 to 2026-12.", result.Content, StringComparison.Ordinal);
        Assert.Contains("- Gudang: 1 hari (20%)", result.Content, StringComparison.Ordinal);
        Assert.Equal(12, _hr.SummaryFetches.Count);
        Assert.Empty(_hr.Fetches);
    }

    [Fact]
    public async Task E4_a_pie_of_a_year_comes_from_the_hr_systems_counts()
    {
        var result = await CountAsync(("jenis", "pie"), ("dari", "2026"));

        Assert.Equal([79, 2, 3], Assert.Single(result.Chart!.Series).Values);
        Assert.Equal(84, result.RecordCount);
    }

    [Theory]
    [InlineData("per", "karyawan", "karyawan")]
    [InlineData("hitung", "jumlah terlambat", "terlambat")]
    [InlineData("hitung", "rata-rata jam masuk", "jam masuk")]
    [InlineData("pendidikan", "S1", "pendidikan")]
    public async Task E6_what_needs_the_days_is_refused_for_a_long_period_with_a_request_to_narrow_it(string argument, string value, string named)
    {
        var result = await CountAsync((argument, value), ("dari", "2026-01-01"), ("sampai", "2026-12-31"));

        Assert.False(result.Succeeded);
        Assert.Contains($"so {named} needs a period of at most 3 months", result.Content, StringComparison.Ordinal);
        Assert.Contains("ask them to narrow the period; do not guess", result.Content, StringComparison.Ordinal);
        Assert.Empty(_hr.SummaryFetches);
    }

    [Fact]
    public async Task E7_the_days_of_one_employee_over_a_year_are_refused_the_same_way()
    {
        var result = await DataAsync(("karyawan", "Budi"), ("dari", "2026"));

        Assert.False(result.Succeeded);
        Assert.Contains("so karyawan needs a period of at most 3 months", result.Content, StringComparison.Ordinal);
    }

    // --- F. The HR system ---

    [Fact]
    public async Task F7_when_the_hr_system_fails_the_last_copy_is_used_and_its_day_is_said()
    {
        await DataAsync(("dari", "2026-12-01"));
        _clock.Now = Sunday.AddDays(1);
        _hr.Failure = new RemoteToolServerException(RemoteToolServerError.Unreachable, "The HR system is not reachable.");

        var result = await DataAsync(("karyawan", "K-001"), ("dari", "2026-12-02"));

        Assert.True(result.Succeeded);
        Assert.StartsWith("Data as of 2026-12-20: the HR system could not be reached today", result.Content, StringComparison.Ordinal);
        Assert.Contains("the HR system could not be reached today", Toolbox.AnswerInstructions(Today.AddDays(1), [result]), StringComparison.Ordinal);
    }

    [Fact]
    public async Task F8_an_hr_outage_without_a_copy_becomes_an_error_the_model_must_pass_on()
    {
        _hr.Failure = new RemoteToolServerException(RemoteToolServerError.Unreachable, "The HR system is not reachable.");

        var result = await CountAsync(("per", "status"), ("jenis", "pie"), ("dari", "2026-12-01"));

        Assert.False(result.Succeeded);
        Assert.Null(result.Chart);
        Assert.Contains("The HR system could not be asked. Tell the user that the attendance data is not available right now; do not guess.", result.Content, StringComparison.Ordinal);
    }

    [Fact]
    public async Task F9_two_questions_about_one_month_at_once_ask_the_hr_system_once()
    {
        _ = Toolbox; // created before both calls, so they share its cache
        await Task.WhenAll(DataAsync(("dari", "2026-12-01")), CountAsync(("per", "status"), ("dari", "2026-12-01")));

        Assert.Single(_hr.Fetches);
    }

    [Fact]
    public async Task Cancellation_is_not_turned_into_a_tool_error()
    {
        _hr.Failure = new OperationCanceledException();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => DataAsync(("dari", "2026-12-01")));
    }

    // --- G. Help and other tools ---

    [Fact]
    public async Task G1_the_help_tool_lists_the_questions_and_charts_without_asking_the_hr_system()
    {
        var result = await RunAsync(AttendanceTools.HelpTool, ("dari", "kemarin"), ("per", "lokasi"));

        Assert.True(result.Succeeded);
        Assert.Equal(0, result.RecordCount);
        Assert.Empty(_hr.Fetches);
        Assert.Contains("a pie chart of days per status (Hadir, Sakit, Cuti)", result.Content, StringComparison.Ordinal);
        // Measured: "A chart can also count one status only" was listed as "pie chart hari tidak hadir per karyawan".
        Assert.Contains("A pie per departemen and a bar chart can also count one status only", result.Content, StringComparison.Ordinal);
        // The answer source dropdown is gone: the picker chooses Karyawan for a message about employees.
        Assert.Contains("is asked in a separate message", result.Content, StringComparison.Ordinal);
        Assert.DoesNotContain("answer source", result.Content, StringComparison.Ordinal);
    }

    [Fact]
    public async Task G2_after_only_the_help_tool_the_answer_round_is_told_there_is_no_attendance_data_to_show()
    {
        // Measured end to end: with the help text framed as <attendance_data>, "ada pilihan chart apa aja?" after an
        // attendance answer began with attendance the model made up (a table with an employee who does not exist).
        var help = await RunAsync(AttendanceTools.HelpTool);

        var instructions = Toolbox.AnswerInstructions(Today, [help]);

        Assert.Contains("There is no attendance data in it", instructions, StringComparison.Ordinal);
        Assert.Contains(help.Content.Trim(), instructions, StringComparison.Ordinal);
        Assert.DoesNotContain("<attendance_data>", instructions, StringComparison.Ordinal);
    }

    [Fact]
    public async Task G3_the_help_tool_with_a_lookup_is_answered_as_data()
    {
        var help = await RunAsync(AttendanceTools.HelpTool);
        var data = await DataAsync(("dari", "2026-12-15"));

        var instructions = Toolbox.AnswerInstructions(Today, [help, data]);

        Assert.Contains("<attendance_data>", instructions, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("cari_absensi")]
    [InlineData("data_karyawan")]
    public async Task Another_tool_is_unknown_here_and_the_attendance_tools_are_named(string tool)
    {
        var result = await RunAsync(tool, ("dari", "2026-12-01"));

        Assert.False(result.Succeeded);
        Assert.Contains("Use data_absensi, jumlah_absensi or bantuan_absensi.", result.Content, StringComparison.Ordinal);
        Assert.Empty(_hr.Fetches);
    }

    // --- The answer round ---

    [Fact]
    public void The_answer_round_gets_every_result_as_data_to_answer_from()
    {
        ChatToolResult[] results =
        [
            new("- 2026-12-02: Budi Santoso (K-001, Produksi) Hadir, terlambat; masuk 08:25, pulang 17:20", Succeeded: true, RecordCount: 1),
            new("The HR system is not reachable. Tell the user that the attendance data is not available right now; do not guess.", Succeeded: false, RecordCount: 0),
        ];

        var instructions = Toolbox.AnswerInstructions(Today, results).ReplaceLineEndings("\n");

        Assert.Contains("Today is 2026-12-20 (Sunday)", instructions, StringComparison.Ordinal);
        Assert.Contains("Copy names, dates, times, statuses, numbers and percentages exactly", instructions, StringComparison.Ordinal);
        var data = instructions[instructions.IndexOf("<attendance_data>\n", StringComparison.Ordinal)..];
        Assert.EndsWith("</attendance_data>", data, StringComparison.Ordinal);
        Assert.Contains(results[0].Content, data, StringComparison.Ordinal);
        Assert.Contains(results[1].Content, data, StringComparison.Ordinal);
        Assert.DoesNotContain("Examples:", instructions, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Counts_per_group_are_given_every_group_and_charts_only_their_numbers()
    {
        var result = await CountAsync(("per", "dept"), ("status", "tidak hadir"), ("jenis", "pie"), ("dari", "2026-12-01"), ("sampai", "2026-12-31"));

        var instructions = Toolbox.AnswerInstructions(Today, [result with { Table = null }]);

        Assert.Contains("give every group listed in the data with its numbers, including the last one", instructions, StringComparison.Ordinal);
        Assert.Contains("already drawn", instructions, StringComparison.Ordinal);
        Assert.Contains("Grafik di atas menunjukkan", instructions, StringComparison.Ordinal);
        // Measured: under a pie drawn as asked, llama3.1:8b copied the example about another split (2 of 2).
        Assert.DoesNotContain("hanya bisa dibagi", instructions, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_list_of_days_gets_no_rules_about_groups_charts_or_old_data()
    {
        var result = await DataAsync(("karyawan", "K-001"), ("dari", "2026-12-02"));

        var instructions = Toolbox.AnswerInstructions(Today, [result]);

        Assert.DoesNotContain("every group", instructions, StringComparison.Ordinal);
        Assert.DoesNotContain("chart", instructions, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("could not be reached", instructions, StringComparison.Ordinal);
    }

    // --- Follow-up questions ---

    [Fact]
    public void A_follow_up_is_rewritten_with_rules_and_examples_about_attendance()
    {
        var guide = Toolbox.FollowUp;

        Assert.Equal(("employee attendance", "attendance"), (guide.About, guide.Topic));
        Assert.Equal(3, guide.Rules.Count);
        Assert.StartsWith("The last message goes on from the earlier question", guide.Rules[0], StringComparison.Ordinal);
        Assert.Equal(7, guide.Examples.Count);
        Assert.All(guide.Examples, example => Assert.Contains("\" -> \"", example, StringComparison.Ordinal));
    }

    [Fact]
    public void The_examples_of_a_rewrite_name_nobody_and_nothing_of_the_data()
    {
        // A small model copies examples; a copied value then shows instead of passing for an answer.
        var values = Staff.All.SelectMany(employee => new[] { employee.EmployeeNumber, employee.Name.Split(' ')[0], employee.Department, employee.City! }).Distinct();

        Assert.All(values, value => Assert.DoesNotContain(Toolbox.FollowUp.Examples, example => example.Contains(value, StringComparison.OrdinalIgnoreCase)));
    }

    [Theory]
    [InlineData("yang sakit saja", "pie absensi per departemen Desember 2026", "it lost \"sakit\" of the last message")]
    [InlineData("mksdnya yng tidak hadir", "pie absensi per departemen yang hadir Desember 2026", "it lost \"tidak hadir\" of the last message")]
    [InlineData("kalau yang telat?", "pie absensi per departemen yang cuti Desember 2026", "it lost \"telat\" of the last message")]
    [InlineData(
        "siapa yang sakit?",
        "siapa yang sakit, karyawan 0098383, Desember 2026?",
        "it adds the employee number \"0098383\" to a question about who: such a question is about everyone")]
    [InlineData(
        "bikin bar",
        "bar absensi per departemen minggu ini",
        "it changes the period: the last message names none, so the period stays exactly as the earlier message wrote it")]
    public void A_rewrite_must_keep_the_status_and_the_period_and_add_no_employee_to_a_question_about_who(string message, string rewritten, string problem) =>
        Assert.Equal([problem], Toolbox.RewriteProblems(new FollowUpRewrite(message, rewritten, "pie absensi per departemen Desember 2026", Today)).Select(problem => problem.Clause));

    [Theory]
    [InlineData("yang sakit saja", "pie absensi per departemen yang Sakit Desember 2026")]
    [InlineData("siapa yang terlambat?", "siapa yang terlambat di departemen Gudang Desember 2026?")]
    [InlineData("siapa yang cuti selain K-002?", "siapa yang cuti selain K-002 Desember 2026?")]
    [InlineData("kalau November 2026?", "pie absensi per departemen November 2026")]
    public void A_rewrite_that_keeps_them_has_no_problems(string message, string rewritten) =>
        Assert.Empty(Toolbox.RewriteProblems(new FollowUpRewrite(message, rewritten, "pie absensi per departemen Desember 2026", Today)));

    // --- What the log is told ---

    /// <summary>Codes and field names only: who was looked for, and that somebody was sick, are not for the log.</summary>
    [Theory]
    [InlineData("2026-12-01", "2026-12-05", "karyawan", "K-002", "")]
    [InlineData("2026-12-01", "2026-12-31", "karyawan", "K-002", "DataIncomplete")]
    [InlineData("2026-12-01", "2026-12-05", "kota", "Gudang", "ReadAsOtherField:kota>dept")]
    [InlineData("2026-08-01", "2026-12-31", "dept", "Gudang", "SummaryUsed")]
    [InlineData("2026-08-01", "2026-12-31", "karyawan", "K-002", "PeriodTooLong")]
    [InlineData("2020-01-01", "2026-12-31", "dept", "Gudang", "PeriodTooLong")]
    [InlineData("besok lusa", "2026-12-31", "dept", "Gudang", "UnreadableValue:dari")]
    [InlineData("", "", "dept", "Gudang", "PeriodMissing")]
    public async Task What_was_decided_is_written_down_by_code(string from, string to, string argument, string value, string decision)
    {
        var result = await DataAsync(("dari", from), ("sampai", to), (argument, value));

        Assert.Equal(decision.Length == 0 ? [] : [decision], result.Details.Decisions.Select(one => one.ToString()));
    }

    [Fact]
    public async Task The_period_and_the_rows_read_are_written_down()
    {
        var details = (await DataAsync(("dari", "2026-12-01"), ("sampai", "2026-12-05"), ("karyawan", "K-002"))).Details;

        Assert.Equal((new DateOnly(2026, 12, 1), new DateOnly(2026, 12, 5)), (details.PeriodFrom, details.PeriodTo));
        Assert.Equal(DummyAttendance.Records.Count(record => record.Date <= new DateOnly(2026, 12, 5)), details.RowsRead);
        Assert.Null(details.DataAsOf);
    }

    /// <summary>A pie of days present and not: per department the slices would only show how large each department is.</summary>
    [Fact]
    public async Task A_pie_that_is_split_another_way_is_written_down()
    {
        var result = await CountAsync(("dari", "2026-12-01"), ("sampai", "2026-12-05"), ("per", "karyawan"), ("jenis", "pie"));

        Assert.Equal(["ChartAdjusted:status"], result.Details.Decisions.Select(one => one.ToString()));
    }

    [Fact]
    public async Task Every_month_asked_for_is_written_down_as_a_call()
    {
        var calls = new RecordingConnectorCallLog();
        var toolbox = AttendanceTools.Create(_hr, _employees, _clock, _definition, calls);

        await toolbox.RunAsync(
            new ChatToolCall(AttendanceTools.DataTool, new Dictionary<string, string> { ["dari"] = "2026-11-20", ["sampai"] = "2026-12-05", ["kota"] = "Bekasi" }), Question, Ct);

        Assert.All(calls.Calls, call => Assert.Equal(("attendance", "rest", ConnectorCallOutcome.Answered), (call.ConnectorId, call.Type, call.Outcome)));
        Assert.Equal(
            [("days", new DateOnly(2026, 11, 1)), ("days", new DateOnly(2026, 12, 1)), ("employees", null)],
            calls.Calls.Select(call => (call.Operation, call.Period?.First)).OrderBy(call => call.Operation).ThenBy(call => call.First));
        Assert.Equal(Staff.All.Count, calls.Calls.Single(call => call.Operation == "employees").RowCount);
    }

    [Fact]
    public async Task An_hr_system_that_is_down_is_written_down()
    {
        _hr.Failure = new RemoteToolServerException(RemoteToolServerError.Unreachable, "down");
        var calls = new RecordingConnectorCallLog();
        var toolbox = AttendanceTools.Create(_hr, _employees, _clock, _definition, calls);

        var result = await toolbox.RunAsync(
            new ChatToolCall(AttendanceTools.DataTool, new Dictionary<string, string> { ["dari"] = "2026-12-01", ["sampai"] = "2026-12-05" }), Question, Ct);

        Assert.Equal(["SystemUnavailable"], result.Details.Decisions.Select(one => one.ToString()));
        Assert.Equal([(1, ConnectorCallOutcome.Unreachable), (2, ConnectorCallOutcome.Unreachable)], calls.Calls.Select(call => (call.Attempt, call.Outcome)));
    }

    private Task<ChatToolResult> DataAsync(params (string Name, string Value)[] arguments) => RunAsync(AttendanceTools.DataTool, arguments);

    private Task<ChatToolResult> CountAsync(params (string Name, string Value)[] arguments) => RunAsync(AttendanceTools.CountTool, arguments);

    private static RestConnectorDefinition With(RestLimits limits) =>
        AttendanceFile.Definition with { Catalog = AttendanceFile.Definition.Catalog with { Limits = limits } };

    // Only a value that is left out ("bukan Gudang") is checked against the question; most tests have none.
    private static readonly AskedQuestion Question = new("Not read by this tool.", new DateOnly(2026, 12, 20));

    private Task<ChatToolResult> RunAsync(string tool, params (string Name, string Value)[] arguments) =>
        Toolbox.RunAsync(new ChatToolCall(tool, arguments.ToDictionary(argument => argument.Name, argument => argument.Value)), Question, Ct);
}
