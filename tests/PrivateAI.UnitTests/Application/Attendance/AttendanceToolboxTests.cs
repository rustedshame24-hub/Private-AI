using PrivateAI.Application.Attendance;
using PrivateAI.Application.Chat;
using PrivateAI.Domain.Conversations;
using static PrivateAI.UnitTests.Application.Attendance.People;

namespace PrivateAI.UnitTests.Application.Attendance;

/// <summary>
/// The two attendance tools the model may call. The toolbox checks and cleans the model's arguments, asks
/// the HR system, and writes the result so a small model can answer from it without doing arithmetic.
/// The model chooses a tool in one round and answers in the next, with the results in its instructions.
/// </summary>
public sealed class AttendanceToolboxTests
{
    private readonly FakeAttendanceSource _hr = new();
    private readonly AttendanceOptions _options = new();

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    // --- What the model is offered ---

    [Fact]
    public void Three_attendance_tools_and_a_help_tool_are_offered_the_attendance_tools_with_a_date_range()
    {
        // Employee data has its own answer source and tools (EmployeeToolbox), so this menu stays short.
        var tools = CreateToolbox().Tools;

        Assert.Equal(
            [AttendanceToolbox.SearchToolName, AttendanceToolbox.SummaryToolName, AttendanceToolbox.ChartToolName, AttendanceToolbox.HelpToolName],
            tools.Select(tool => tool.Name));
        Assert.Empty(tools[3].Parameters);
        Assert.All(tools.Take(3), tool =>
        {
            Assert.Equal(["karyawan", "dept", "dari", "sampai"], tool.Parameters.Take(4).Select(parameter => parameter.Name));
            Assert.Equal(["dari", "sampai"], tool.Parameters.Where(parameter => parameter.Required).Select(parameter => parameter.Name));
        });
    }

    [Fact]
    public void The_chart_tool_also_asks_what_to_split_by_which_chart_type_and_which_status()
    {
        var chart = CreateToolbox().Tools.Single(tool => tool.Name == AttendanceToolbox.ChartToolName);

        Assert.Equal(["karyawan", "dept", "dari", "sampai", "per", "jenis", "status"], chart.Parameters.Select(parameter => parameter.Name));
        Assert.Contains("chart", chart.Description, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void Employee_parameter_tells_the_model_to_keep_leading_zeros()
    {
        var employee = CreateToolbox().Tools[0].Parameters[0];

        Assert.Contains("leading zeros", employee.Description, StringComparison.Ordinal);
    }

    [Fact]
    public void Parameter_descriptions_give_no_sample_values_the_model_could_copy()
    {
        // Measured with llama3.1:8b: a sample employee number in the description was sent for questions
        // about everyone ("who is on leave today?"), so nobody was found.
        var parameters = CreateToolbox().Tools.SelectMany(tool => tool.Parameters).Where(parameter => !parameter.Required);

        Assert.All(parameters, parameter => Assert.DoesNotMatch(@"\d|e\.g\.", parameter.Description));
    }

    // --- cari_absensi ---

    [Fact]
    public async Task Words_of_the_request_given_as_the_employee_are_dropped_for_attendance_too()
    {
        await RunAsync(AttendanceToolbox.SearchToolName, ("karyawan", "data karyawan"), ("dari", "2026-12-01"), ("sampai", "2026-12-01"));

        var lookup = Assert.Single(_hr.Lookups);
        Assert.Null(lookup.EmployeeName);
    }

    [Fact]
    public async Task Employee_with_digits_is_looked_up_by_employee_number()
    {
        _hr.Records.AddRange([Budi(1), Budi(2, clockIn: "08:25")]);

        var result = await RunAsync(AttendanceToolbox.SearchToolName, ("karyawan", "K-001"), ("dari", "2026-12-01"), ("sampai", "2026-12-02"));

        Assert.True(result.Succeeded);
        Assert.Equal(2, result.RecordCount);
        Assert.Equal(new AttendanceLookup("K-001", null, null, December(1), December(2)), Assert.Single(_hr.Lookups));
    }

    [Fact]
    public async Task Employee_without_digits_is_looked_up_by_name()
    {
        await RunAsync(AttendanceToolbox.SearchToolName, ("karyawan", " budi "), ("dari", "2026-12-01"), ("sampai", "2026-12-01"));

        Assert.Equal(new AttendanceLookup(null, "budi", null, December(1), December(1)), Assert.Single(_hr.Lookups));
    }

    [Fact]
    public async Task Leading_zeros_of_an_employee_number_are_kept()
    {
        await RunAsync(AttendanceToolbox.SearchToolName, ("karyawan", "0098383"), ("dari", "2026-01-12"), ("sampai", "2026-01-12"));

        Assert.Equal("0098383", Assert.Single(_hr.Lookups).EmployeeNumber);
    }

    [Theory]
    [InlineData("unknown")]
    [InlineData("Semua")]
    [InlineData("-")]
    [InlineData("N/A")]
    [InlineData("tidak diketahui")]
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
    [InlineData("Department")]
    [InlineData("pegawai")]
    public async Task Placeholder_values_the_model_makes_up_are_ignored(string placeholder)
    {
        await RunAsync(AttendanceToolbox.SearchToolName, ("karyawan", placeholder), ("dept", placeholder), ("dari", "2026-12-01"), ("sampai", "2026-12-01"));

        var lookup = Assert.Single(_hr.Lookups);
        Assert.Null(lookup.EmployeeNumber);
        Assert.Null(lookup.EmployeeName);
        Assert.Null(lookup.Department);
    }

    [Theory]
    [InlineData("nik", "K-001", "K-001", null)]
    [InlineData("nama", "Budi", null, "Budi")]
    public async Task Older_argument_names_nik_and_nama_still_work(string name, string value, string? employeeNumber, string? employeeName)
    {
        await RunAsync(AttendanceToolbox.SearchToolName, (name, value), ("dari", "2026-12-01"), ("sampai", "2026-12-01"));

        var lookup = Assert.Single(_hr.Lookups);
        Assert.Equal(employeeNumber, lookup.EmployeeNumber);
        Assert.Equal(employeeName, lookup.EmployeeName);
    }

    [Theory]
    [InlineData("Gudang")]
    [InlineData("gudang ")]
    public async Task An_employee_that_is_just_the_department_again_is_ignored(string employee)
    {
        // Measured with llama3.1:8b in a follow-up question: karyawan="Gudang", dept="Gudang" found nobody.
        _hr.Records.Add(Agus(7));

        await RunAsync(AttendanceToolbox.SearchToolName, ("karyawan", employee), ("dept", "Gudang"), ("dari", "2026-12-07"));

        var lookup = Assert.Single(_hr.Lookups);
        Assert.Equal((null, null, "Gudang"), (lookup.EmployeeNumber, lookup.EmployeeName, lookup.Department));
    }

    [Fact]
    public async Task Department_is_passed_on()
    {
        _hr.Records.Add(Agus(7));

        await RunAsync(AttendanceToolbox.SearchToolName, ("dept", "Gudang"), ("dari", "2026-12-07"), ("sampai", "2026-12-07"));

        Assert.Equal("Gudang", Assert.Single(_hr.Lookups).Department);
    }

    [Fact]
    public async Task Found_records_are_listed_one_per_line_with_late_and_missing_clock_out_marked()
    {
        _hr.Records.AddRange([Budi(2, clockIn: "08:25", clockOut: "17:20"), Agus(7, clockIn: "07:55", clockOut: null), Siti(3, AttendanceStatus.Sick)]);

        var result = await RunAsync(AttendanceToolbox.SearchToolName, ("dari", "2026-12-01"), ("sampai", "2026-12-18"));

        Assert.Contains("- 2026-12-02: Budi Santoso (K-001, Produksi) Hadir, terlambat; masuk 08:25, pulang 17:20.", result.Content, StringComparison.Ordinal);
        Assert.Contains("- 2026-12-07: Agus Setiawan (K-005, Gudang) Hadir, tanpa absen pulang; masuk 07:55, jam pulang tidak tercatat.", result.Content, StringComparison.Ordinal);
        Assert.Contains("- 2026-12-03: Siti Aminah (K-002, Produksi) Sakit; tanpa jam masuk.", result.Content, StringComparison.Ordinal);
        Assert.Contains("after 08:00", result.Content, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Clocking_in_exactly_at_the_limit_is_not_late()
    {
        _hr.Records.Add(Budi(1, clockIn: "08:00"));

        var result = await RunAsync(AttendanceToolbox.SearchToolName, ("dari", "2026-12-01"), ("sampai", "2026-12-01"));

        Assert.Contains("Hadir; masuk 08:00, pulang 17:05.", result.Content, StringComparison.Ordinal);
        Assert.DoesNotContain("Hadir, terlambat", result.Content, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_missing_clock_in_is_written_out()
    {
        _hr.Records.Add(Budi(1, clockIn: null, clockOut: "17:05"));

        var result = await RunAsync(AttendanceToolbox.SearchToolName, ("dari", "2026-12-01"), ("sampai", "2026-12-01"));

        Assert.Contains("Hadir; tanpa jam masuk, pulang 17:05.", result.Content, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Late_limit_comes_from_the_settings()
    {
        _options.LateAfter = new TimeOnly(7, 30);
        _hr.Records.Add(Budi(1, clockIn: "07:45"));

        var result = await RunAsync(AttendanceToolbox.SearchToolName, ("dari", "2026-12-01"), ("sampai", "2026-12-01"));

        Assert.Contains("Hadir, terlambat", result.Content, StringComparison.Ordinal);
        Assert.Contains("after 07:30", result.Content, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Nothing_found_tells_the_model_to_say_so_instead_of_guessing()
    {
        var result = await RunAsync(AttendanceToolbox.SearchToolName, ("karyawan", "0098383"), ("dari", "2026-01-12"), ("sampai", "2026-01-12"));

        Assert.True(result.Succeeded);
        Assert.Equal(0, result.RecordCount);
        Assert.Contains("No attendance records", result.Content, StringComparison.Ordinal);
        Assert.Contains("0098383", result.Content, StringComparison.Ordinal);
        Assert.Contains("do not guess", result.Content, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_long_list_is_cut_and_the_model_is_told_to_narrow_the_question()
    {
        _options.MaxRecordsForModel = 3;
        _hr.Records.AddRange([.. Enumerable.Range(1, 5).Select(day => Budi(day))]);

        var result = await RunAsync(AttendanceToolbox.SearchToolName, ("dari", "2026-12-01"), ("sampai", "2026-12-05"));

        Assert.Equal(5, result.RecordCount);
        Assert.Contains("2026-12-03", result.Content, StringComparison.Ordinal);
        Assert.DoesNotContain("2026-12-04", result.Content, StringComparison.Ordinal);
        Assert.Contains("first 3 of 5", result.Content, StringComparison.Ordinal);
    }

    // --- ringkasan_absensi ---

    [Fact]
    public async Task Summary_counts_each_kind_of_day_per_employee_with_the_dates()
    {
        _hr.Records.AddRange(
        [
            Budi(1), Budi(2, clockIn: "08:25"), Budi(9, clockIn: "08:12"),
            Agus(7, clockOut: null), Agus(8),
            Siti(3, AttendanceStatus.Sick), Siti(4, AttendanceStatus.Sick), Siti(10, AttendanceStatus.Leave),
        ]);

        var result = await RunAsync(AttendanceToolbox.SummaryToolName, ("dari", "2026-12-01"), ("sampai", "2026-12-18"));

        Assert.True(result.Succeeded);
        Assert.Equal(8, result.RecordCount);
        Assert.Contains(
            "- Budi Santoso (K-001, Produksi): 3 hari tercatat; hadir 3; terlambat 2 (2026-12-02 08:25, 2026-12-09 08:12); tanpa absen pulang 0; sakit 0; cuti 0.",
            result.Content, StringComparison.Ordinal);
        Assert.Contains(
            "- Siti Aminah (K-002, Produksi): 3 hari tercatat; hadir 0; terlambat 0; tanpa absen pulang 0; sakit 2 (2026-12-03, 2026-12-04); cuti 1 (2026-12-10).",
            result.Content, StringComparison.Ordinal);
        Assert.Contains("tanpa absen pulang 1 (2026-12-07)", result.Content, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Summary_of_nothing_tells_the_model_no_data_was_found()
    {
        var result = await RunAsync(AttendanceToolbox.SummaryToolName, ("dept", "Keuangan"), ("dari", "2026-12-01"), ("sampai", "2026-12-18"));

        Assert.Equal(0, result.RecordCount);
        Assert.Contains("No attendance records", result.Content, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Search_and_summary_draw_no_chart()
    {
        _hr.Records.Add(Budi(1));

        var search = await RunAsync(AttendanceToolbox.SearchToolName, ("dari", "2026-12-01"));
        var summary = await RunAsync(AttendanceToolbox.SummaryToolName, ("dari", "2026-12-01"));

        Assert.Null(search.Chart);
        Assert.Null(summary.Chart);
    }

    // --- status: which days cari_absensi and ringkasan_absensi return ---

    [Fact]
    public void Search_and_summary_also_offer_an_optional_status()
    {
        var tools = CreateToolbox().Tools.Where(tool => tool.Name is AttendanceToolbox.SearchToolName or AttendanceToolbox.SummaryToolName);

        Assert.All(tools, tool =>
        {
            Assert.Equal(["karyawan", "dept", "dari", "sampai", "status"], tool.Parameters.Select(parameter => parameter.Name));
            Assert.False(tool.Parameters[^1].Required);
            Assert.Contains("hadir, sakit, cuti, tidak hadir", tool.Parameters[^1].Description, StringComparison.Ordinal);
        });
    }

    [Fact]
    public async Task Search_with_a_status_lists_only_the_days_with_that_status()
    {
        // Measured with qwen3:8b: without this filter, the one Cuti day among 27 Hadir days of Gudang was missed and
        // the answer said everyone was present.
        _hr.Records.AddRange([Agus(1), Agus(2), Siti(3, AttendanceStatus.Sick), Budi(4), Siti(10, AttendanceStatus.Leave)]);

        var result = await RunAsync(AttendanceToolbox.SearchToolName, ("dari", "2026-12-01"), ("sampai", "2026-12-31"), ("status", "tidak hadir"));

        Assert.True(result.Succeeded);
        Assert.Equal(2, result.RecordCount);
        Assert.StartsWith("2 attendance records with status Sakit or Cuti (tidak hadir) from 2026-12-01 to 2026-12-31:", result.Content, StringComparison.Ordinal);
        Assert.Contains("- 2026-12-03: Siti Aminah (K-002, Produksi) Sakit; tanpa jam masuk.", result.Content, StringComparison.Ordinal);
        Assert.Contains("- 2026-12-10: Siti Aminah (K-002, Produksi) Cuti; tanpa jam masuk.", result.Content, StringComparison.Ordinal);
        Assert.DoesNotContain("Hadir", result.Content, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("sakit", "2026-12-03", "2026-12-10")]
    [InlineData("yang cuti", "2026-12-10", "2026-12-03")]
    [InlineData("absen", "2026-12-03", "2026-12-01")]
    [InlineData("hadir", "2026-12-01", "2026-12-03")]
    public async Task Words_the_model_may_use_for_the_listed_status_are_understood(string status, string listed, string left)
    {
        _hr.Records.AddRange([Budi(1), Siti(3, AttendanceStatus.Sick), Siti(10, AttendanceStatus.Leave)]);

        var result = await RunAsync(AttendanceToolbox.SearchToolName, ("dari", "2026-12-01"), ("sampai", "2026-12-31"), ("status", status));

        Assert.Contains($"- {listed}:", result.Content, StringComparison.Ordinal);
        Assert.DoesNotContain($"- {left}:", result.Content, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("semua")]
    [InlineData("kehadiran")]
    [InlineData(" ")]
    public async Task A_status_meaning_attendance_in_general_lists_every_status(string status)
    {
        _hr.Records.AddRange([Budi(1), Siti(3, AttendanceStatus.Sick)]);

        var result = await RunAsync(AttendanceToolbox.SearchToolName, ("dari", "2026-12-01"), ("sampai", "2026-12-31"), ("status", status));

        Assert.Equal(2, result.RecordCount);
        Assert.StartsWith("2 attendance records from", result.Content, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_status_no_day_has_is_an_answer_and_not_missing_data()
    {
        _hr.Records.AddRange([Agus(1), Agus(2)]);

        var result = await RunAsync(AttendanceToolbox.SearchToolName, ("dept", "Gudang"), ("dari", "2026-12-01"), ("sampai", "2026-12-31"), ("status", "cuti"));

        Assert.True(result.Succeeded);
        Assert.Equal(0, result.RecordCount);
        Assert.Contains("None of the 2 attendance records in department \"Gudang\" from 2026-12-01 to 2026-12-31 has status Cuti.", result.Content, StringComparison.Ordinal);
        Assert.DoesNotContain("No attendance records", result.Content, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_status_on_dates_without_any_records_is_still_nothing_found()
    {
        var result = await RunAsync(AttendanceToolbox.SearchToolName, ("dari", "2026-12-01"), ("sampai", "2026-12-31"), ("status", "sakit"));

        Assert.Equal(0, result.RecordCount);
        Assert.Contains("No attendance records", result.Content, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_status_the_hr_system_does_not_record_includes_every_status_and_says_so()
    {
        // Late is no status but a mark on days present; refusing it would leave the question unanswered.
        _hr.Records.AddRange([Budi(1, clockIn: "08:20"), Siti(3, AttendanceStatus.Sick)]);

        var result = await RunAsync(AttendanceToolbox.SearchToolName, ("dari", "2026-12-01"), ("sampai", "2026-12-31"), ("status", "terlambat"));

        Assert.True(result.Succeeded);
        Assert.Equal(2, result.RecordCount);
        Assert.Contains("Hadir, terlambat", result.Content, StringComparison.Ordinal);
        Assert.EndsWith("The HR system records no status 'terlambat', so every status is included; late days are marked terlambat.", result.Content, StringComparison.Ordinal);
    }

    [Fact]
    public async Task The_status_filter_also_applies_to_a_department_written_in_other_letter_case()
    {
        // The model sent dept="gudang" for the measured question; the HR system writes "Gudang".
        _hr.Records.AddRange([Agus(1), Agus(2), new AttendanceRecord("K-006", "Rina Marlina", "Gudang", December(18), null, null, AttendanceStatus.Leave)]);

        var result = await RunAsync(AttendanceToolbox.SearchToolName, ("dept", "gudang"), ("dari", "2026-12-01"), ("sampai", "2026-12-31"), ("status", "tidak hadir"));

        Assert.Equal(1, result.RecordCount);
        Assert.Contains("- 2026-12-18: Rina Marlina (K-006, Gudang) Cuti; tanpa jam masuk.", result.Content, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Summary_with_a_status_keeps_only_employees_with_such_a_day_and_all_their_counts()
    {
        _hr.Records.AddRange([Budi(1), Budi(2), Siti(3, AttendanceStatus.Sick), Siti(4, AttendanceStatus.Leave)]);

        var result = await RunAsync(AttendanceToolbox.SummaryToolName, ("dari", "2026-12-01"), ("sampai", "2026-12-31"), ("status", "sakit"));

        Assert.Equal(2, result.RecordCount);
        Assert.StartsWith(
            "Attendance summary from 2026-12-01 to 2026-12-31 of the employees with at least one day of status Sakit, one line per employee with all their days:",
            result.Content, StringComparison.Ordinal);
        Assert.Contains(
            "- Siti Aminah (K-002, Produksi): 2 hari tercatat; hadir 0; terlambat 0; tanpa absen pulang 0; sakit 1 (2026-12-03); cuti 1 (2026-12-04).",
            result.Content, StringComparison.Ordinal);
        Assert.DoesNotContain("Budi", result.Content, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Summary_with_a_status_nobody_had_says_so()
    {
        _hr.Records.AddRange([Budi(1), Budi(2)]);

        var result = await RunAsync(AttendanceToolbox.SummaryToolName, ("dari", "2026-12-01"), ("sampai", "2026-12-31"), ("status", "sakit"));

        Assert.Equal(0, result.RecordCount);
        Assert.Contains("None of the 2 attendance records from 2026-12-01 to 2026-12-31 has status Sakit.", result.Content, StringComparison.Ordinal);
    }

    // --- grafik_absensi ---

    [Fact]
    public async Task A_pie_counts_the_days_per_status_and_is_drawn_for_the_user()
    {
        _hr.Records.AddRange([Budi(1), Budi(2, clockIn: "08:25"), Agus(7), Siti(3, AttendanceStatus.Sick), Siti(10, AttendanceStatus.Leave)]);

        var result = await RunAsync(AttendanceToolbox.ChartToolName, ("dari", "2026-12-01"), ("sampai", "2026-12-31"), ("per", "status"), ("jenis", "pie"));

        Assert.True(result.Succeeded);
        Assert.Equal(5, result.RecordCount);
        var chart = Assert.IsType<MessageChart>(result.Chart);
        Assert.Equal(ChartKind.Pie, chart.Kind);
        Assert.Equal("Jumlah hari per status", chart.Title);
        Assert.Equal(["Hadir", "Sakit", "Cuti"], chart.Categories);
        Assert.Equal([3, 1, 1], Assert.Single(chart.Series).Values);
        // The code gives the shares too: measured, llama3.1:8b worked out "96,3%" for 94% itself.
        Assert.Contains("count of days (hari)", result.Content, StringComparison.Ordinal);
        Assert.Contains("- Hadir: 3 hari (60%)", result.Content, StringComparison.Ordinal);
        Assert.Contains("- Sakit: 1 hari (20%)", result.Content, StringComparison.Ordinal);
        Assert.Contains("- Cuti: 1 hari (20%)", result.Content, StringComparison.Ordinal);
        Assert.Contains("Ranked from most to fewest days: Hadir 3; Sakit and Cuti 1 each.", result.Content, StringComparison.Ordinal);
    }

    [Fact]
    public async Task The_code_ranks_the_slices_for_the_model_naming_ties_together()
    {
        // Measured with 27/26/26 days present: "Gudang dan Quality Control sama-sama 33%" (2 of 2).
        var departments = new[] { ("A", 3), ("B", 1), ("C", 4), ("D", 1), ("E", 1) };
        foreach (var (department, days) in departments)
        {
            _hr.Records.AddRange(Enumerable.Range(1, days).Select(day =>
                new AttendanceRecord($"K-{department}", $"Karyawan {department}", department, December(day), null, null, AttendanceStatus.Present)));
        }

        var result = await RunAsync(AttendanceToolbox.ChartToolName, ("dari", "2026-12-01"), ("sampai", "2026-12-31"), ("per", "dept"), ("jenis", "pie"));

        Assert.Contains("Ranked from most to fewest days present: C 4; A 3; B, D and E 1 each.", result.Content, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Shares_are_whole_percents_that_add_up_to_100()
    {
        _hr.Records.AddRange([Budi(1), Budi(2), Siti(3, AttendanceStatus.Sick)]);

        var result = await RunAsync(AttendanceToolbox.ChartToolName, ("dari", "2026-12-01"), ("sampai", "2026-12-03"));

        Assert.Contains("- Hadir: 2 hari (67%)", result.Content, StringComparison.Ordinal);
        Assert.Contains("- Sakit: 1 hari (33%)", result.Content, StringComparison.Ordinal);
        Assert.Contains("- Cuti: 0 hari (0%)", result.Content, StringComparison.Ordinal);
    }

    [Fact]
    public async Task The_chart_result_is_data_only_because_instructions_inside_the_data_are_ignored()
    {
        _hr.Records.Add(Budi(1));

        var result = await RunAsync(AttendanceToolbox.ChartToolName, ("dari", "2026-12-01"));

        Assert.DoesNotContain("Do not", result.Content, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("Tell the user", result.Content, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_status_that_did_not_occur_is_still_counted_as_zero()
    {
        _hr.Records.AddRange([Budi(1), Budi(2)]);

        var result = await RunAsync(AttendanceToolbox.ChartToolName, ("dari", "2026-12-01"), ("sampai", "2026-12-02"));

        Assert.Equal([2, 0, 0], Assert.Single(result.Chart!.Series).Values);
    }

    [Theory]
    [InlineData("status", ChartKind.Pie)]
    [InlineData(null, ChartKind.Pie)]
    [InlineData("karyawan", ChartKind.Bar)]
    [InlineData("dept", ChartKind.Bar)]
    [InlineData("tanggal", ChartKind.Bar)]
    public async Task Without_a_chart_type_a_split_by_status_is_a_pie_and_any_other_split_is_bars(string? per, ChartKind expected)
    {
        _hr.Records.Add(Budi(1));
        (string, string)[] arguments = per is null ? [("dari", "2026-12-01")] : [("dari", "2026-12-01"), ("per", per)];

        var result = await RunAsync(AttendanceToolbox.ChartToolName, arguments);

        Assert.Equal(expected, result.Chart!.Kind);
    }

    [Theory]
    [InlineData("status")]
    [InlineData(null)] // "grafik batang absensi" without saying what per: bars per status
    public async Task A_status_split_can_also_be_drawn_as_bars(string? per)
    {
        _hr.Records.AddRange([Budi(1), Siti(1, AttendanceStatus.Sick)]);
        (string, string)[] arguments = per is null ? [("dari", "2026-12-01"), ("jenis", "bar")] : [("dari", "2026-12-01"), ("per", per), ("jenis", "bar")];

        var result = await RunAsync(AttendanceToolbox.ChartToolName, arguments);

        Assert.Equal(ChartKind.Bar, result.Chart!.Kind);
        Assert.Equal(["Hadir", "Sakit", "Cuti"], result.Chart.Categories);
        Assert.Equal([1, 1, 0], Assert.Single(result.Chart.Series).Values);
    }

    [Theory]
    [InlineData("karyawan")]
    [InlineData("tanggal")]
    public async Task A_pie_per_employee_or_per_day_splits_by_status_and_the_model_is_told_so(string per)
    {
        // "pie chart karyawan ... berdasarkan status": a small model sends per="karyawan" because of the word (4 of 4).
        _hr.Records.AddRange([Budi(1), Siti(1, AttendanceStatus.Sick), Agus(2)]);

        var result = await RunAsync(AttendanceToolbox.ChartToolName, ("dari", "2026-12-01"), ("per", per), ("jenis", "pie"));

        Assert.Equal(ChartKind.Pie, result.Chart!.Kind);
        Assert.Equal(["Hadir", "Sakit", "Cuti"], result.Chart.Categories);
        Assert.Contains("A pie chart can only be split by status or by department, so the split by status was drawn.", result.Content, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_pie_per_department_shows_each_departments_share_of_the_days_present()
    {
        // Measured: "tampilkan data absensi desember 2026 pie per department" -> per="dept", jenis="pie" (3 of 3).
        _hr.Records.AddRange([Budi(1), Budi(2), Siti(1, AttendanceStatus.Sick), Agus(1)]);

        var result = await RunAsync(AttendanceToolbox.ChartToolName, ("dari", "2026-12-01"), ("sampai", "2026-12-31"), ("per", "dept"), ("jenis", "pie"));

        var chart = result.Chart!;
        Assert.Equal((ChartKind.Pie, "Jumlah hari hadir per departemen"), (chart.Kind, chart.Title));
        Assert.Equal(["Gudang", "Produksi"], chart.Categories);
        var series = Assert.Single(chart.Series);
        Assert.Equal("Hadir", series.Name);
        Assert.Equal([1, 2], series.Values);
        Assert.Contains("count of days present (hari hadir)", result.Content, StringComparison.Ordinal);
        Assert.Contains("- Gudang: 1 hari (33%)", result.Content, StringComparison.Ordinal);
        Assert.Contains("- Produksi: 2 hari (67%)", result.Content, StringComparison.Ordinal);
        Assert.DoesNotContain("can only be split", result.Content, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_pie_per_department_with_more_than_six_departments_folds_the_smallest_into_one_slice()
    {
        // Six is the number of palette colors that stay apart next to each other in a pie; gray "Lainnya" comes last.
        var departments = new[] { ("A", 9), ("B", 8), ("C", 7), ("D", 6), ("E", 5), ("F", 4), ("G", 2), ("H", 1) };
        foreach (var (department, days) in departments)
        {
            _hr.Records.AddRange(Enumerable.Range(1, days).Select(day =>
                new AttendanceRecord($"K-{department}", $"Karyawan {department}", department, December(day), null, null, AttendanceStatus.Present)));
        }

        var result = await RunAsync(AttendanceToolbox.ChartToolName, ("dari", "2026-12-01"), ("sampai", "2026-12-31"), ("per", "dept"), ("jenis", "pie"));

        Assert.Equal(["A", "B", "C", "D", "E", "F", "Lainnya (2 departemen)"], result.Chart!.Categories);
        Assert.Equal([9, 8, 7, 6, 5, 4, 3], result.Chart.Series[0].Values);
        Assert.Contains("- Lainnya (2 departemen): 3 hari (7%)", result.Content, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_pie_per_department_keeps_the_largest_departments_in_name_order()
    {
        var departments = new[] { ("Z", 9), ("Y", 1), ("X", 8), ("W", 7), ("V", 6), ("U", 5), ("T", 4) };
        foreach (var (department, days) in departments)
        {
            _hr.Records.AddRange(Enumerable.Range(1, days).Select(day =>
                new AttendanceRecord($"K-{department}", $"Karyawan {department}", department, December(day), null, null, AttendanceStatus.Present)));
        }

        var result = await RunAsync(AttendanceToolbox.ChartToolName, ("dari", "2026-12-01"), ("sampai", "2026-12-31"), ("per", "dept"), ("jenis", "pie"));

        Assert.Equal(["T", "U", "V", "W", "X", "Z", "Lainnya (1 departemen)"], result.Chart!.Categories);
    }

    [Fact]
    public async Task A_pie_per_department_with_fewer_than_two_slices_splits_by_status_instead()
    {
        // One department ("pie chart absensi departemen Produksi"), or only one with days present: a pie of one
        // whole slice says nothing, the split by status of the same records does.
        _hr.Records.AddRange([Budi(1), Siti(2, AttendanceStatus.Sick), Agus(3, clockIn: null)]);
        _hr.Records[^1] = _hr.Records[^1] with { Status = AttendanceStatus.Leave };

        var result = await RunAsync(AttendanceToolbox.ChartToolName, ("dari", "2026-12-01"), ("sampai", "2026-12-31"), ("per", "dept"), ("jenis", "pie"));

        Assert.Equal(("Jumlah hari per status", ChartKind.Pie), (result.Chart!.Title, result.Chart.Kind));
        Assert.Equal([1, 1, 1], result.Chart.Series[0].Values);
    }

    // --- status: which days a chart counts ---

    [Fact]
    public async Task A_pie_per_department_of_days_not_present_counts_sick_and_leave_days()
    {
        // The user's own question, after a pie per department: "mksdnya per status kehadiran perdepartment yng
        // tidak hadir". Without a status the model put "departemen yang tidak hadir" in dept and found nothing.
        _hr.Records.AddRange([Budi(1), Siti(2, AttendanceStatus.Sick), Siti(3, AttendanceStatus.Leave), Agus(1), Agus(2)]);
        _hr.Records[^1] = _hr.Records[^1] with { Status = AttendanceStatus.Sick };

        var result = await RunAsync(AttendanceToolbox.ChartToolName,
            ("dari", "2026-12-01"), ("sampai", "2026-12-31"), ("per", "dept"), ("jenis", "pie"), ("status", "tidak hadir"));

        var chart = result.Chart!;
        Assert.Equal((ChartKind.Pie, "Jumlah hari tidak hadir per departemen"), (chart.Kind, chart.Title));
        Assert.Equal(["Gudang", "Produksi"], chart.Categories);
        var series = Assert.Single(chart.Series);
        Assert.Equal("Tidak hadir", series.Name);
        Assert.Equal([1, 2], series.Values);
        Assert.Contains("count of days not present (hari tidak hadir: Sakit or Cuti)", result.Content, StringComparison.Ordinal);
        Assert.Contains("- Produksi: 2 hari (67%)", result.Content, StringComparison.Ordinal);
        Assert.Contains("Ranked from most to fewest days not present: Produksi 2; Gudang 1.", result.Content, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Bars_with_a_status_show_only_that_status()
    {
        _hr.Records.AddRange([Budi(1), Siti(2, AttendanceStatus.Sick), Siti(3, AttendanceStatus.Leave), Agus(1)]);

        var result = await RunAsync(AttendanceToolbox.ChartToolName,
            ("dari", "2026-12-01"), ("sampai", "2026-12-31"), ("per", "karyawan"), ("jenis", "bar"), ("status", "sakit"));

        var chart = result.Chart!;
        Assert.Equal((ChartKind.Bar, "Jumlah hari sakit per karyawan"), (chart.Kind, chart.Title));
        var series = Assert.Single(chart.Series);
        Assert.Equal("Sakit", series.Name);
        Assert.Equal([0, 1, 0], series.Values);
    }

    [Fact]
    public async Task A_pie_per_status_of_days_not_present_shows_sick_and_leave_only()
    {
        _hr.Records.AddRange([Budi(1), Siti(2, AttendanceStatus.Sick), Siti(3, AttendanceStatus.Leave), Siti(4, AttendanceStatus.Leave)]);

        var result = await RunAsync(AttendanceToolbox.ChartToolName,
            ("dari", "2026-12-01"), ("sampai", "2026-12-31"), ("jenis", "pie"), ("status", "Tidak Hadir"));

        Assert.Equal("Jumlah hari tidak hadir per status", result.Chart!.Title);
        Assert.Equal(["Sakit", "Cuti"], result.Chart.Categories);
        Assert.Equal([1, 2], result.Chart.Series[0].Values);
    }

    [Fact]
    public async Task A_split_by_status_ignores_a_single_status_which_would_be_one_whole_slice()
    {
        _hr.Records.AddRange([Budi(1), Siti(2, AttendanceStatus.Sick)]);

        var result = await RunAsync(AttendanceToolbox.ChartToolName,
            ("dari", "2026-12-01"), ("sampai", "2026-12-31"), ("jenis", "pie"), ("status", "sakit"));

        Assert.Equal("Jumlah hari per status", result.Chart!.Title);
        Assert.Equal(["Hadir", "Sakit", "Cuti"], result.Chart.Categories);
    }

    [Fact]
    public async Task Employees_per_day_with_a_status_count_only_that_status()
    {
        _hr.Records.AddRange([Budi(1), Siti(1, AttendanceStatus.Sick), Agus(2)]);

        var result = await RunAsync(AttendanceToolbox.ChartToolName,
            ("dari", "2026-12-01"), ("sampai", "2026-12-02"), ("per", "tanggal"), ("status", "absen"));

        Assert.Equal("Jumlah karyawan tidak hadir per tanggal", result.Chart!.Title);
        Assert.Equal(["Sakit", "Cuti"], result.Chart.Series.Select(series => series.Name));
        Assert.Equal([1, 0], result.Chart.Series[0].Values);
    }

    [Theory]
    [InlineData("hadir", "Jumlah hari hadir per karyawan")]
    [InlineData("masuk", "Jumlah hari hadir per karyawan")]
    [InlineData("Sakit", "Jumlah hari sakit per karyawan")]
    [InlineData("cuti", "Jumlah hari cuti per karyawan")]
    [InlineData("tidak masuk", "Jumlah hari tidak hadir per karyawan")]
    [InlineData("sakit dan cuti", "Jumlah hari tidak hadir per karyawan")]
    [InlineData("semua", "Jumlah hari per karyawan")]
    [InlineData("status", "Jumlah hari per karyawan")]
    public async Task Words_the_model_may_use_for_the_status_are_understood(string status, string title)
    {
        _hr.Records.Add(Budi(1));

        var result = await RunAsync(AttendanceToolbox.ChartToolName, ("dari", "2026-12-01"), ("per", "karyawan"), ("status", status));

        Assert.Equal(title, result.Chart!.Title);
    }

    [Theory]
    [InlineData("kehadiran")] // measured: "per status kehadiran perdepartment yng tidak hadir" after a lost rewrite
    [InlineData("status kehadiran")]
    [InlineData("absensi")]
    [InlineData("attendance")]
    public async Task Words_for_attendance_in_general_count_every_status(string status)
    {
        _hr.Records.AddRange([Budi(1), Siti(2, AttendanceStatus.Sick)]);

        var result = await RunAsync(AttendanceToolbox.ChartToolName, ("dari", "2026-12-01"), ("sampai", "2026-12-31"), ("per", "karyawan"), ("status", status));

        Assert.Equal("Jumlah hari per karyawan", result.Chart!.Title);
    }

    [Theory]
    [InlineData("yang tidak hadir", "Jumlah hari tidak hadir per karyawan")]
    [InlineData("hari sakit", "Jumlah hari sakit per karyawan")]
    [InlineData("yang cuti", "Jumlah hari cuti per karyawan")]
    public async Task A_status_written_with_yang_or_hari_is_understood(string status, string title)
    {
        _hr.Records.AddRange([Budi(1), Siti(2, AttendanceStatus.Sick)]);

        var result = await RunAsync(AttendanceToolbox.ChartToolName, ("dari", "2026-12-01"), ("sampai", "2026-12-31"), ("per", "karyawan"), ("status", status));

        Assert.Equal(title, result.Chart!.Title);
    }

    [Fact]
    public async Task An_unknown_status_is_refused_with_the_choices_before_the_HR_system_is_asked()
    {
        var result = await RunAsync(AttendanceToolbox.ChartToolName, ("dari", "2026-12-01"), ("status", "terlambat"));

        Assert.False(result.Succeeded);
        Assert.Contains("'status' must be one of hadir, sakit, cuti, tidak hadir (got 'terlambat')", result.Content, StringComparison.Ordinal);
        Assert.Empty(_hr.Lookups);
    }

    // --- dept that the HR system does not know ---

    [Fact]
    public async Task A_chart_per_department_ignores_a_department_that_does_not_exist_and_says_so()
    {
        // Measured: per="dept" with dept="departemen yang tidak hadir" found nothing, answered "Maaf ...".
        _hr.Records.AddRange([Budi(1), Agus(1)]);

        var result = await RunAsync(AttendanceToolbox.ChartToolName,
            ("dari", "2026-12-01"), ("per", "dept"), ("dept", "departemen yang tidak hadir"));

        Assert.Equal(["Gudang", "Produksi"], result.Chart!.Categories);
        Assert.Equal(2, result.RecordCount);
        // Last and as a fact: measured, the note as the first line was answered with "Tidak bisa menampilkan ..." (1 of 2).
        Assert.StartsWith("A bar chart", result.Content, StringComparison.Ordinal);
        Assert.EndsWith("Every department is in the chart; the HR system has no department named 'departemen yang tidak hadir'.", result.Content, StringComparison.Ordinal);
        Assert.Equal([null, "departemen yang tidak hadir"], _hr.Lookups.Select(lookup => lookup.Department).Reverse());
    }

    [Fact]
    public async Task Other_lookups_of_a_department_that_does_not_exist_name_the_departments_there_are()
    {
        _hr.Records.AddRange([Budi(1), Agus(1)]);

        var result = await RunAsync(AttendanceToolbox.SearchToolName, ("dari", "2026-12-01"), ("dept", "Keuangan"));

        Assert.True(result.Succeeded);
        Assert.Equal(0, result.RecordCount);
        Assert.Null(result.Chart);
        Assert.Contains("There is no department named 'Keuangan' on these dates. The departments are: Gudang, Produksi.", result.Content, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_department_written_in_other_letter_case_is_still_found()
    {
        _hr.Records.AddRange([Budi(1), Agus(1)]);

        var result = await RunAsync(AttendanceToolbox.SearchToolName, ("dari", "2026-12-01"), ("dept", "gudang"));

        Assert.Equal(1, result.RecordCount);
        Assert.Contains("Agus Setiawan (K-005, Gudang)", result.Content, StringComparison.Ordinal);
        Assert.DoesNotContain("no department", result.Content, StringComparison.Ordinal);
    }

    [Fact]
    public async Task An_employee_who_is_not_in_the_department_is_simply_not_found()
    {
        // Gudang exists; Budi is in Produksi. Asked again without dept, Budi's records would only name Produksi.
        _hr.Records.AddRange([Budi(1), Agus(1)]);

        var result = await RunAsync(AttendanceToolbox.SearchToolName, ("dari", "2026-12-01"), ("karyawan", "Budi"), ("dept", "Gudang"));

        Assert.Equal(0, result.RecordCount);
        Assert.DoesNotContain("no department", result.Content, StringComparison.Ordinal);
        Assert.Single(_hr.Lookups);
    }

    [Fact]
    public async Task A_department_on_dates_without_any_records_is_simply_not_found()
    {
        _hr.Records.Add(Budi(1));

        var result = await RunAsync(AttendanceToolbox.SearchToolName, ("dari", "2026-11-02"), ("dept", "Keuangan"));

        Assert.Equal(0, result.RecordCount);
        Assert.DoesNotContain("no department", result.Content, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Bars_per_employee_stack_each_employees_days_per_status_in_employee_number_order()
    {
        _hr.Records.AddRange(
        [
            Agus(7), Budi(1), Budi(2, clockIn: "08:25"),
            Siti(3, AttendanceStatus.Sick), Siti(10, AttendanceStatus.Leave), Siti(11, AttendanceStatus.Leave),
        ]);

        var result = await RunAsync(AttendanceToolbox.ChartToolName, ("dari", "2026-12-01"), ("sampai", "2026-12-31"), ("per", "karyawan"), ("jenis", "bar"));

        var chart = result.Chart!;
        Assert.Equal(ChartKind.Bar, chart.Kind);
        Assert.Equal("Jumlah hari per karyawan", chart.Title);
        Assert.Equal(["Budi Santoso (K-001)", "Siti Aminah (K-002)", "Agus Setiawan (K-005)"], chart.Categories);
        Assert.Equal(["Hadir", "Sakit", "Cuti"], chart.Series.Select(series => series.Name));
        Assert.Equal([2, 0, 1], chart.Series[0].Values);
        Assert.Equal([0, 1, 0], chart.Series[1].Values);
        Assert.Equal([0, 2, 0], chart.Series[2].Values);
        Assert.Contains("- Siti Aminah (K-002): Hadir 0, Sakit 1, Cuti 2", result.Content, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Bars_per_department_count_days_and_bars_per_day_count_employees()
    {
        _hr.Records.AddRange([Budi(2), Agus(1), Agus(2), Siti(1, AttendanceStatus.Sick)]);

        var perDepartment = await RunAsync(AttendanceToolbox.ChartToolName, ("dari", "2026-12-01"), ("sampai", "2026-12-02"), ("per", "dept"));
        var perDay = await RunAsync(AttendanceToolbox.ChartToolName, ("dari", "2026-12-01"), ("sampai", "2026-12-02"), ("per", "tanggal"));

        Assert.Equal("Jumlah hari per departemen", perDepartment.Chart!.Title);
        Assert.Equal(["Gudang", "Produksi"], perDepartment.Chart.Categories);
        Assert.Equal([2, 1], perDepartment.Chart.Series[0].Values); // Hadir
        Assert.Equal([0, 1], perDepartment.Chart.Series[1].Values); // Sakit
        Assert.Contains("count of days (hari)", perDepartment.Content, StringComparison.Ordinal);
        Assert.Equal("Jumlah karyawan per tanggal", perDay.Chart!.Title);
        Assert.Contains("count of employees (karyawan)", perDay.Content, StringComparison.Ordinal);
        Assert.Equal(["2026-12-01", "2026-12-02"], perDay.Chart.Categories);
        Assert.Equal([1, 2], perDay.Chart.Series[0].Values);
        Assert.Equal([1, 0], perDay.Chart.Series[1].Values);
    }

    [Theory]
    [InlineData("departemen", "batang", "Jumlah hari per departemen", ChartKind.Bar)]
    [InlineData("per karyawan", "bar chart", "Jumlah hari per karyawan", ChartKind.Bar)]
    [InlineData("Harian", "kolom", "Jumlah karyawan per tanggal", ChartKind.Bar)]
    [InlineData("Status", "Lingkaran", "Jumlah hari per status", ChartKind.Pie)]
    [InlineData("pegawai", "Pie Chart", "Jumlah hari per status", ChartKind.Pie)]
    public async Task Words_the_model_may_use_for_the_split_and_the_type_are_understood(string per, string type, string title, ChartKind kind)
    {
        _hr.Records.Add(Budi(1));

        var result = await RunAsync(AttendanceToolbox.ChartToolName, ("dari", "2026-12-01"), ("per", per), ("jenis", type));

        Assert.Equal((title, kind), (result.Chart!.Title, result.Chart.Kind));
    }

    [Theory]
    [InlineData("")]
    [InlineData("None")]
    [InlineData("semua")]
    [InlineData("per")]
    [InlineData("jenis")]
    public async Task Placeholder_split_and_type_give_a_pie_by_status(string placeholder)
    {
        _hr.Records.Add(Budi(1));

        var result = await RunAsync(AttendanceToolbox.ChartToolName, ("dari", "2026-12-01"), ("per", placeholder), ("jenis", placeholder));

        Assert.Equal(("Jumlah hari per status", ChartKind.Pie), (result.Chart!.Title, result.Chart.Kind));
    }

    [Theory]
    [InlineData("per", "lokasi", "status, karyawan, dept, tanggal")]
    [InlineData("jenis", "garis", "pie, bar")]
    public async Task An_unknown_split_or_type_is_refused_with_the_choices_before_asking_the_hr_system(string argument, string value, string choices)
    {
        var result = await RunAsync(AttendanceToolbox.ChartToolName, ("dari", "2026-12-01"), (argument, value));

        Assert.False(result.Succeeded);
        Assert.Null(result.Chart);
        Assert.Contains(choices, result.Content, StringComparison.Ordinal);
        Assert.Contains(value, result.Content, StringComparison.Ordinal);
        Assert.Empty(_hr.Lookups);
    }

    [Fact]
    public async Task A_chart_of_nothing_draws_nothing_and_tells_the_model_no_data_was_found()
    {
        var result = await RunAsync(AttendanceToolbox.ChartToolName, ("dept", "Keuangan"), ("dari", "2026-12-01"), ("sampai", "2026-12-18"));

        Assert.True(result.Succeeded);
        Assert.Equal(0, result.RecordCount);
        Assert.Null(result.Chart);
        Assert.Contains("No attendance records", result.Content, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_chart_with_too_many_bars_is_refused_and_the_model_is_told_to_narrow_the_question()
    {
        _options.MaxChartCategories = 2;
        _hr.Records.AddRange([Budi(1), Budi(2), Budi(3)]);

        var result = await RunAsync(AttendanceToolbox.ChartToolName, ("dari", "2026-12-01"), ("sampai", "2026-12-03"), ("per", "tanggal"));

        Assert.False(result.Succeeded);
        Assert.Equal(3, result.RecordCount);
        Assert.Null(result.Chart);
        Assert.Contains("at most 2", result.Content, StringComparison.Ordinal);
        Assert.Contains("narrow", result.Content, StringComparison.Ordinal);
    }

    [Fact]
    public async Task An_hr_outage_draws_no_chart()
    {
        _hr.Failure = new AttendanceSourceException(AttendanceSourceError.Unavailable, "The HR system is not reachable.");

        var result = await RunAsync(AttendanceToolbox.ChartToolName, ("dari", "2026-12-01"));

        Assert.False(result.Succeeded);
        Assert.Null(result.Chart);
    }

    // --- Arguments the model gets wrong ---

    [Theory]
    [InlineData("12 jan 2026")]
    [InlineData("12/01/2026")]
    [InlineData("2026-02-30")]
    public async Task Date_in_another_format_is_refused_with_the_format_expected(string date)
    {
        var result = await RunAsync(AttendanceToolbox.SearchToolName, ("dari", date), ("sampai", "2026-12-01"));

        Assert.False(result.Succeeded);
        Assert.Contains("yyyy-MM-dd", result.Content, StringComparison.Ordinal);
        Assert.Empty(_hr.Lookups);
    }

    [Fact]
    public async Task Without_any_date_the_model_is_asked_for_one()
    {
        var result = await RunAsync(AttendanceToolbox.SearchToolName, ("karyawan", "K-001"));

        Assert.False(result.Succeeded);
        Assert.Contains("dari", result.Content, StringComparison.Ordinal);
        Assert.Empty(_hr.Lookups);
    }

    [Theory]
    [InlineData("dari")]
    [InlineData("sampai")]
    public async Task One_date_alone_means_that_single_day(string given)
    {
        await RunAsync(AttendanceToolbox.SearchToolName, (given, "2026-12-02"));

        var lookup = Assert.Single(_hr.Lookups);
        Assert.Equal((December(2), December(2)), (lookup.From, lookup.To));
    }

    [Fact]
    public async Task Dates_in_the_wrong_order_are_swapped()
    {
        await RunAsync(AttendanceToolbox.SearchToolName, ("dari", "2026-12-18"), ("sampai", "2026-12-01"));

        var lookup = Assert.Single(_hr.Lookups);
        Assert.Equal((December(1), December(18)), (lookup.From, lookup.To));
    }

    [Fact]
    public async Task A_range_longer_than_the_limit_is_refused()
    {
        _options.MaxRangeDays = 31;

        var result = await RunAsync(AttendanceToolbox.SearchToolName, ("dari", "2026-01-01"), ("sampai", "2026-03-01"));

        Assert.False(result.Succeeded);
        Assert.Contains("31 days", result.Content, StringComparison.Ordinal);
        Assert.Empty(_hr.Lookups);
    }

    [Fact]
    public async Task Unknown_tool_is_reported_with_the_tools_that_exist()
    {
        var result = await RunAsync("hapus_absensi", ("dari", "2026-12-01"));

        Assert.False(result.Succeeded);
        Assert.Contains("Use cari_absensi, ringkasan_absensi, grafik_absensi or bantuan_absensi.", result.Content, StringComparison.Ordinal);
        Assert.Empty(_hr.Lookups);
    }

    [Fact]
    public async Task An_employee_tool_is_unknown_here_so_the_two_answer_sources_do_not_mix()
    {
        var result = await RunAsync("data_karyawan");

        Assert.False(result.Succeeded);
        Assert.Empty(_hr.Lookups);
    }

    [Fact]
    public void The_attendance_instructions_name_no_employee_tool()
    {
        var instructions = CreateToolbox().Instructions(December(18));

        Assert.DoesNotContain("data_karyawan", instructions, StringComparison.Ordinal);
        Assert.DoesNotContain("jumlah_karyawan", instructions, StringComparison.Ordinal);
    }

    // --- HR system problems ---

    [Fact]
    public async Task HR_system_outage_becomes_an_error_the_model_must_pass_on()
    {
        _hr.Failure = new AttendanceSourceException(AttendanceSourceError.Unavailable, "The HR system is not reachable at http://localhost:5090/.");

        var result = await RunAsync(AttendanceToolbox.SearchToolName, ("dari", "2026-12-01"), ("sampai", "2026-12-01"));

        Assert.False(result.Succeeded);
        Assert.Contains("not reachable", result.Content, StringComparison.Ordinal);
        Assert.Contains("do not guess", result.Content, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Cancellation_is_not_turned_into_a_tool_error()
    {
        _hr.Failure = new OperationCanceledException();

        await Assert.ThrowsAsync<OperationCanceledException>(
            () => RunAsync(AttendanceToolbox.SearchToolName, ("dari", "2026-12-01"), ("sampai", "2026-12-01")));
    }

    // --- Instructions for the two rounds ---

    [Fact]
    public void Choosing_a_tool_is_explained_with_today_and_examples_whose_dates_are_worked_out_from_it()
    {
        var instructions = CreateToolbox().Instructions(December(18));

        Assert.Contains("Today is 2026-12-18 (Friday)", instructions, StringComparison.Ordinal);
        Assert.Contains("leading zeros", instructions, StringComparison.Ordinal);
        Assert.Contains("dari=\"2026-12-07\", sampai=\"2026-12-13\"", instructions, StringComparison.Ordinal); // last week
        Assert.Contains("dari=\"2026-12-01\", sampai=\"2026-12-07\"", instructions, StringComparison.Ordinal); // first week of this month
        Assert.Contains("dari=\"2026-12-01\", sampai=\"2026-12-18\"", instructions, StringComparison.Ordinal); // this month
    }

    [Fact]
    public void A_question_about_what_can_be_done_is_sent_to_the_help_tool()
    {
        // Measured: "ada pilihan chart apa aja?" got "Maaf, saya tidak bisa mengetahui pilihan chart apa yang tersedia".
        // A rule to answer it without a tool failed 4 of 4: with tools offered, llama3.1:8b calls one anyway.
        var instructions = CreateToolbox().Instructions(December(18));

        Assert.Contains($"If the user asks what you can do or which charts you can make, call {AttendanceToolbox.HelpToolName}", instructions, StringComparison.Ordinal);
        Assert.Contains($"\"grafik apa saja yang bisa kamu buat?\" -> {AttendanceToolbox.HelpToolName}()", instructions, StringComparison.Ordinal);
    }

    [Fact]
    public async Task The_help_tool_lists_the_questions_and_charts_without_asking_the_hr_system()
    {
        var result = await RunAsync(AttendanceToolbox.HelpToolName);

        Assert.True(result.Succeeded);
        Assert.Equal(0, result.RecordCount);
        Assert.Null(result.Chart);
        Assert.Empty(_hr.Lookups);
        Assert.Contains("pie chart of days per status (Hadir, Sakit, Cuti)", result.Content, StringComparison.Ordinal);
        Assert.Contains("bar chart per karyawan, per departemen or per tanggal", result.Content, StringComparison.Ordinal);
        Assert.Contains("clock-in and clock-out", result.Content, StringComparison.Ordinal);
        // Employee data has its own answer source, so the help says where to ask for it instead of listing it.
        Assert.Contains(
            "Employee data (NIK, department, education, city, birth date and birthdays, age, join date, length of service, address) is asked with the answer source Karyawan.",
            result.Content, StringComparison.Ordinal);
        // Measured: "A chart can also count one status only" was listed as "pie chart hari tidak hadir per karyawan".
        Assert.Contains("A pie per departemen and a bar chart can also count one status only", result.Content, StringComparison.Ordinal);
    }

    [Fact]
    public async Task The_help_tool_ignores_any_arguments_the_model_sends()
    {
        var result = await RunAsync(AttendanceToolbox.HelpToolName, ("dari", "kemarin"), ("per", "lokasi"));

        Assert.True(result.Succeeded);
        Assert.Empty(_hr.Lookups);
    }

    [Fact]
    public void A_status_the_user_asks_about_is_explained_with_examples_for_the_listing_tool()
    {
        var instructions = CreateToolbox().Instructions(December(18));

        Assert.Contains("A status the user asks about (hadir, sakit, cuti, tidak hadir) goes in status, never in dept", instructions, StringComparison.Ordinal);
        Assert.Contains("Leave status out for attendance in general and for late arrivals (terlambat)", instructions, StringComparison.Ordinal);
        Assert.Contains(
            $"-> {AttendanceToolbox.SearchToolName}(dept=\"produksi\", dari=\"2026-12-01\", sampai=\"2026-12-18\", status=\"tidak hadir\")",
            instructions, StringComparison.Ordinal);
        Assert.Contains("sampai=\"2026-12-13\", status=\"sakit\")", instructions, StringComparison.Ordinal);
    }

    [Fact]
    public void The_first_week_of_a_month_is_spelled_out()
    {
        // Measured after the chart tool was added: "minggu pertama Desember" was sometimes sent as 2026-11-27 to 2026-12-04.
        var instructions = CreateToolbox().Instructions(December(18));

        Assert.Contains("The first week of a month (minggu pertama) is day 1 to day 7 of that month", instructions, StringComparison.Ordinal);
    }

    [Fact]
    public void The_chart_tool_is_explained_as_only_for_chart_requests_with_examples()
    {
        var instructions = CreateToolbox().Instructions(December(18));

        Assert.Contains($"Use {AttendanceToolbox.ChartToolName} only when the user asks for a chart", instructions, StringComparison.Ordinal);
        Assert.Contains(
            $"{AttendanceToolbox.ChartToolName}(dari=\"2026-12-01\", sampai=\"2026-12-18\", per=\"status\", jenis=\"pie\")",
            instructions, StringComparison.Ordinal);
        Assert.Contains("per=\"karyawan\", jenis=\"bar\")", instructions, StringComparison.Ordinal);
    }

    [Fact]
    public void The_answer_round_gets_every_result_as_data_to_answer_from()
    {
        ChatToolResult[] results =
        [
            new("- 2026-12-02: Budi Santoso (K-001, Produksi) Hadir, terlambat; masuk 08:25, pulang 17:20.", Succeeded: true, RecordCount: 1),
            new("The HR API is not reachable. Tell the user that the attendance data is not available right now; do not guess.", Succeeded: false, RecordCount: 0),
        ];

        var instructions = CreateToolbox().AnswerInstructions(December(18), results).ReplaceLineEndings("\n");

        Assert.Contains("Today is 2026-12-18 (Friday)", instructions, StringComparison.Ordinal);
        Assert.Contains("Copy names, dates, times and statuses exactly", instructions, StringComparison.Ordinal);
        var data = instructions[instructions.IndexOf("<attendance_data>\n", StringComparison.Ordinal)..];
        Assert.EndsWith("</attendance_data>", data, StringComparison.Ordinal);
        Assert.Contains(results[0].Content, data, StringComparison.Ordinal);
        Assert.Contains(results[1].Content, data, StringComparison.Ordinal);
    }

    [Fact]
    public void When_a_chart_was_drawn_the_answer_round_is_told_it_is_already_shown_and_to_use_only_its_numbers()
    {
        // Measured: with this inside <attendance_data> (which the model is told to ignore instructions in),
        // llama3.1:8b replied "Tidak dapat menampilkan grafik" and computed its own percentages.
        var chart = new MessageChart(ChartKind.Pie, "Jumlah hari per status", ["Hadir", "Sakit", "Cuti"], [new("Hari", [79, 2, 3])]);

        var instructions = CreateToolbox().AnswerInstructions(December(18), [new("- Hadir: 79 hari (94%)", true, 84, chart)]);

        Assert.Contains("already drawn", instructions, StringComparison.Ordinal);
        Assert.Contains("never say that you cannot show", instructions, StringComparison.Ordinal);
        Assert.Contains("do not calculate other numbers or percentages", instructions, StringComparison.Ordinal);
        Assert.Contains("Grafik di atas menunjukkan", instructions, StringComparison.Ordinal);
    }

    [Fact]
    public void The_answer_round_is_told_how_to_explain_a_chart_split_another_way_than_asked()
    {
        // Measured: with only "a pie chart can only show the split by status" inside the data, llama3.1:8b
        // answered "pie per department" with "Maaf, saya tidak bisa menampilkan ..." under the drawn pie (3 of 3).
        var chart = new MessageChart(ChartKind.Pie, "Jumlah hari per status", ["Hadir", "Sakit", "Cuti"], [new("Hari", [79, 2, 3])]);

        var instructions = CreateToolbox().AnswerInstructions(December(18),
            [new("- Hadir: 79 hari (94%)\nA pie chart can only be split by status or by department, so the split by status was drawn.", true, 84, chart)]);

        Assert.Contains("split by status instead", instructions, StringComparison.Ordinal);
        // An example sentence: measured, without one it wrote "tidak dapat menampilkan data per tanggal" (1 of 2).
        Assert.Contains("Pie chart hanya bisa dibagi per status atau per departemen", instructions, StringComparison.Ordinal);
        Assert.Contains("grafik batang", instructions, StringComparison.Ordinal);
        Assert.Contains("never apologise", instructions, StringComparison.Ordinal);
    }

    [Fact]
    public void A_chart_drawn_as_asked_gets_no_example_about_another_split()
    {
        // Measured: under a pie of days not present per department, llama3.1:8b copied "Pie chart hanya bisa dibagi
        // ... Untuk per tanggal, minta grafik batang." (2 of 2), once as its whole answer.
        var chart = new MessageChart(ChartKind.Pie, "Jumlah hari tidak hadir per departemen", ["Gudang", "Produksi"], [new("Tidak hadir", [1, 2])]);

        var instructions = CreateToolbox().AnswerInstructions(December(18), [new("- Gudang: 1 hari (33%)", true, 3, chart)]);

        Assert.Contains("Grafik di atas menunjukkan", instructions, StringComparison.Ordinal);
        Assert.DoesNotContain("split by status instead", instructions, StringComparison.Ordinal);
        Assert.DoesNotContain("hanya bisa dibagi", instructions, StringComparison.Ordinal);
    }

    [Fact]
    public void Without_a_chart_the_answer_round_says_nothing_about_charts()
    {
        var instructions = CreateToolbox().AnswerInstructions(December(18), [new("No attendance records.", true, 0)]);

        Assert.DoesNotContain("chart", instructions, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void Greetings_and_thanks_are_answered_without_a_tool()
    {
        // Measured after follow-ups were rewritten: "terima kasih" alone called bantuan_absensi (1 of 2).
        var instructions = CreateToolbox().Instructions(December(18));

        Assert.Contains("(a greeting or thanks, for example), reply briefly without calling a tool", instructions, StringComparison.Ordinal);
    }

    [Fact]
    public void The_answer_round_is_not_shown_how_to_call_tools()
    {
        var instructions = CreateToolbox().AnswerInstructions(December(18), [new("No attendance records.", true, 0)]);

        Assert.DoesNotContain("Examples:", instructions, StringComparison.Ordinal);
    }

    private AttendanceToolbox CreateToolbox() => new(_hr, _options);

    private Task<ChatToolResult> RunAsync(string tool, params (string Name, string Value)[] arguments) =>
        CreateToolbox().RunAsync(
            new ChatToolCall(tool, arguments.ToDictionary(argument => argument.Name, argument => argument.Value)), Ct);
}
