using PrivateAI.Application.Attendance;
using PrivateAI.Application.Chat;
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
    public void Two_tools_are_offered_each_with_employee_department_and_a_date_range()
    {
        var tools = CreateToolbox().Tools;

        Assert.Equal([AttendanceToolbox.SearchToolName, AttendanceToolbox.SummaryToolName], tools.Select(tool => tool.Name));
        Assert.All(tools, tool =>
        {
            Assert.Equal(["karyawan", "dept", "dari", "sampai"], tool.Parameters.Select(parameter => parameter.Name));
            Assert.Equal(["dari", "sampai"], tool.Parameters.Where(parameter => parameter.Required).Select(parameter => parameter.Name));
        });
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
        await RunAsync(AttendanceToolbox.SearchToolName, ("karyawan", employee), ("dept", "Gudang"), ("dari", "2026-12-07"));

        var lookup = Assert.Single(_hr.Lookups);
        Assert.Equal((null, null, "Gudang"), (lookup.EmployeeNumber, lookup.EmployeeName, lookup.Department));
    }

    [Fact]
    public async Task Department_is_passed_on()
    {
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
        Assert.Contains("cari_absensi", result.Content, StringComparison.Ordinal);
        Assert.Empty(_hr.Lookups);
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
