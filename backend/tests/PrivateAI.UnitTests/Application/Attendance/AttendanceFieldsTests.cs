using System.Globalization;
using PrivateAI.SharedKernel.Charts;
using PrivateAI.Sources.Attendance;
using PrivateAI.Sources.Querying;

namespace PrivateAI.UnitTests.Application.Attendance;

/// <summary>
/// What can be asked about attendance, run through the generic query engine over the dummy HR system's December
/// (<see cref="DummyAttendance"/>): the scenarios A–E of docs/arsitektur/03-hasil-ukur.md ("Query absensi"), with the
/// arguments a model sends. The code filters, counts and works out late days, shares and averages.
/// </summary>
public sealed class AttendanceFieldsTests
{
    private const int MaxItems = 40;

    private static readonly QueryContext Today = new(new DateOnly(2026, 12, 20));

    private static readonly AttendanceFields Catalog = new(new AttendanceOptions());

    // --- A. Days ---

    [Fact]
    public void A1_a_day_is_written_with_its_status_late_mark_and_times()
    {
        var text = Write(Run(("karyawan", "K-001"), ("tanggal", "2026-12-02")));

        Assert.Contains("The HR system lists 1 karyawan with 1 attendance record matching karyawan 'K-001' and tanggal on 2026-12-02 (terlambat = clocking in after 08:00):", text, StringComparison.Ordinal);
        Assert.Contains("- 2026-12-02: Budi Santoso (K-001, Produksi) Hadir, terlambat; masuk 08:25, pulang 17:20", text, StringComparison.Ordinal);
    }

    [Fact]
    public void A_list_of_days_says_how_many_days_and_how_many_employees_it_has()
    {
        // Measured: two late days of one employee were answered with "2 orang".
        var days = Run(("status", "tidak hadir"));
        var employees = days.Matches.Select(row => row.Record.EmployeeNumber).Distinct().Count();

        Assert.True(employees < days.Matches.Count, "The test data has no employee with two such days.");
        Assert.Contains($"The HR system lists {employees} karyawan with {days.Matches.Count} attendance records matching", Write(days), StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("tidak hadir")]
    [InlineData("yang tidak hadir")]
    [InlineData("absen")]
    [InlineData("sakit, cuti")]
    public void A3_absent_in_a_department_is_its_sick_and_leave_days(string status) =>
        Assert.Equal(["2026-12-18 K-006 Cuti"], Days(Run(("dept", "gudang"), ("status", status))));

    [Fact]
    public void A4_A6_late_days_missing_clock_outs_and_sick_days_are_found()
    {
        Assert.Equal(["2026-12-03 K-002 Sakit", "2026-12-04 K-002 Sakit"], Days(Run(("status", "sakit"))));
        Assert.Equal(["2026-12-15 K-003 Hadir"], Days(Run(("terlambat", "ya"), ("tanggal", "2026-12-14 sampai 2026-12-20"))));
        Assert.Equal(["2026-12-07 K-005 Hadir"], Days(Run(("tanpa_absen_pulang", "ya"))));
    }

    [Fact]
    public void A4_a_missing_clock_out_is_written_out()
    {
        Assert.Contains(
            "- 2026-12-07: Agus Setiawan (K-005, Gudang) Hadir, tanpa absen pulang; masuk 07:55, jam pulang tidak tercatat",
            Write(Run(("tanpa_absen_pulang", "ya"))),
            StringComparison.Ordinal);
    }

    [Fact]
    public void A7_days_of_the_week_are_read_from_the_date()
    {
        Assert.Equal(
            ["2026-12-04 K-002 Sakit", "2026-12-11 K-004 Cuti", "2026-12-18 K-006 Cuti"],
            Days(Run(("hari", "Jumat"), ("status", "tidak hadir"))));
    }

    [Fact]
    public void A8_attendance_is_filtered_by_the_employees_details()
    {
        Assert.Equal(
            ["2026-12-02 K-001 Hadir", "2026-12-09 K-001 Hadir", "2026-12-15 K-003 Hadir"],
            Days(Run(("pendidikan", "S1"), ("terlambat", "ya"))));
        Assert.Equal(6, Run(("kota", "Karawang"), ("tanggal", "2026-12-01 sampai 2026-12-08")).Matches.Count);
    }

    [Fact]
    public void A9_a_long_list_is_cut_and_the_model_is_told_to_narrow_it()
    {
        var text = Write(Run());

        Assert.Contains("Only the first 40 of 84 attendance records are listed; ask the user to narrow the question.", text, StringComparison.Ordinal);
        Assert.DoesNotContain("All 84 of them", text, StringComparison.Ordinal);
    }

    [Fact]
    public void F6_late_given_as_a_status_is_read_as_the_late_days()
    {
        var result = Run(("status", "terlambat"));

        Assert.Equal(["2026-12-02 K-001 Hadir", "2026-12-09 K-001 Hadir", "2026-12-15 K-003 Hadir"], Days(result));
        Assert.Contains("'terlambat' is not a status; it was read as terlambat.", result.Notes);
    }

    [Theory]
    [InlineData("kehadiran")]
    [InlineData("status kehadiran")]
    public void Attendance_in_general_given_as_a_status_keeps_every_status(string status) =>
        Assert.Equal(84, Run(("status", status)).Matches.Count);

    [Fact]
    public void Clock_times_are_compared_as_times()
    {
        var result = Run(("jam_masuk", ">08:10"));

        Assert.Equal(["2026-12-02 K-001 Hadir", "2026-12-09 K-001 Hadir", "2026-12-15 K-003 Hadir"], Days(result));
        Assert.Equal(["jam masuk 08:11 or more"], result.Filters);
    }

    [Fact]
    public void The_longest_late_arrival_is_found_in_minutes()
    {
        var result = Run(("hitung", "menit terlambat tertinggi"));

        Assert.Equal(40d, result.Overall!.Value);
        Assert.Equal("K-003", Assert.Single(result.Overall.Holders).Record.EmployeeNumber);
    }

    [Fact]
    public void Sunday_as_a_day_is_a_filter_not_the_week_field() =>
        Assert.Equal(["hari Minggu"], Run(("hari", "Minggu")).Filters);

    [Fact]
    public void Counts_per_department_name_who_was_late_absent_or_without_a_clock_out()
    {
        var text = Write(Run(("per", "dept")));

        Assert.Contains(
            "- Gudang: 28 hari (34%); hadir 27; terlambat 0; tanpa absen pulang 1 (Agus Setiawan (K-005) 2026-12-07); sakit 0; cuti 1 (Rina Marlina (K-006) 2026-12-18)",
            text,
            StringComparison.Ordinal);
    }

    // --- B. Per employee ---

    [Fact]
    public void B1_counts_per_employee_name_the_late_days_with_their_times()
    {
        Assert.Contains(
            "- Budi Santoso (K-001): 14 hari (100%); hadir 14; terlambat 2 (2026-12-02 08:25, 2026-12-09 08:12); tanpa absen pulang 0; sakit 0; cuti 0",
            Write(Run(("karyawan", "Budi"), ("per", "karyawan"))),
            StringComparison.Ordinal);
    }

    [Fact]
    public void B2_counts_per_employee_of_a_department()
    {
        var text = Write(Run(("dept", "Gudang"), ("per", "karyawan")));

        Assert.Contains("- Agus Setiawan (K-005): 14 hari (50%); hadir 14; terlambat 0; tanpa absen pulang 1 (2026-12-07); sakit 0; cuti 0", text, StringComparison.Ordinal);
        Assert.Contains("- Rina Marlina (K-006): 14 hari (50%); hadir 13; terlambat 0; tanpa absen pulang 0; sakit 0; cuti 1 (2026-12-18)", text, StringComparison.Ordinal);
    }

    [Fact]
    public void B3_the_employee_late_most_often_is_found()
    {
        var table = Run(("per", "karyawan"), ("hitung", "jumlah terlambat"), ("urut", "terbanyak"), ("teratas", "1")).Groups!;

        var row = Assert.Single(table.Rows);
        Assert.Equal(("Budi Santoso (K-001)", 2d), (row.Label, row.Value!.Value));
    }

    [Fact]
    public void B4_employees_tied_for_most_days_absent_are_both_named()
    {
        var table = Run(("per", "karyawan"), ("hitung", "jumlah tidak hadir"), ("urut", "paling sering"), ("teratas", "1")).Groups!;

        Assert.Equal(["Siti Aminah (K-002)", "Dewi Kartika (K-004)"], table.Rows.Select(row => row.Label));
    }

    [Fact]
    public void B5_the_average_clock_in_is_worked_out_over_the_days_present_and_written_as_a_time()
    {
        var result = Run(("per", "karyawan"), ("hitung", "rata-rata jam masuk"));

        var budi = DummyAttendance.Records.Where(record => record is { EmployeeNumber: "K-001", ClockIn: not null }).Average(record => record.ClockIn!.Value.ToTimeSpan().TotalMinutes);
        Assert.Equal(Math.Round(budi, 1, MidpointRounding.AwayFromZero), result.Groups!.Rows[0].Value!.Value);
        Assert.Matches(@"- Budi Santoso \(K-001\): average jam masuk 0[78]:\d\d, 14 hari", Write(result));
    }

    [Fact]
    public void B6_the_share_of_days_present_of_one_employee()
    {
        Assert.Equal(
            "Persen hadir of the 14 attendance records matching karyawan 'Rina': 93% (13 of 14 hari).",
            Write(Run(("karyawan", "Rina"), ("hitung", "persen kehadiran"))));
    }

    // --- C. Per department, status, date and day ---

    [Fact]
    public void C1_days_per_status_with_their_shares()
    {
        var text = Write(Run(("per", "status")));

        Assert.Contains("- Hadir: 79 hari (94%)\n- Sakit: 2 hari (2%)\n- Cuti: 3 hari (4%)", text.ReplaceLineEndings("\n"), StringComparison.Ordinal);
    }

    [Fact]
    public void C2_C3_days_absent_and_the_share_present_per_department()
    {
        Assert.Equal([1, 2, 2], Run(("per", "dept"), ("status", "tidak hadir")).Groups!.Rows.Select(row => row.Members.Count));
        Assert.Equal([96d, 93d, 93d], Run(("per", "dept"), ("hitung", "persen hadir")).Groups!.Rows.Select(row => row.Value!.Value));
    }

    [Fact]
    public void C4_employees_absent_per_date_are_counted_and_named()
    {
        var result = Run(("per", "tanggal"), ("status", "tidak hadir"));

        Assert.Equal(["2026-12-03", "2026-12-04", "2026-12-10", "2026-12-11", "2026-12-18"], result.Groups!.Rows.Select(row => row.Label));
        Assert.Contains("- 2026-12-03: 1 karyawan: Siti Aminah (K-002)", Write(result), StringComparison.Ordinal);
    }

    [Fact]
    public void C5_the_day_of_the_week_with_most_absences()
    {
        var table = Run(("per", "hari"), ("status", "tidak hadir"), ("urut", "terbanyak")).Groups!;

        Assert.Equal([("Jumat", 3), ("Kamis", 2)], table.Rows.Select(row => (row.Label, row.Members.Count)));
    }

    [Fact]
    public void C6_C8_late_days_per_department_and_city_include_the_zeros()
    {
        Assert.Equal([("Gudang", 0d), ("Produksi", 2d), ("Quality Control", 1d)], Values(Run(("per", "dept"), ("hitung", "jumlah terlambat"))));
        Assert.Equal([("Bekasi", 3d), ("Cikarang", 0d), ("Karawang", 0d)], Values(Run(("per", "kota"), ("hitung", "jumlah telat"))));
    }

    [Fact]
    public void C7_days_absent_per_education_level_follow_the_ladder()
    {
        Assert.Equal([("SMK", 0d), ("D3", 3d), ("S1", 2d)], Values(Run(("per", "pendidikan"), ("hitung", "jumlah tidak hadir"))));
    }

    [Fact]
    public void C9_status_per_department()
    {
        var table = Run(("per", "dept, status")).Groups!;

        Assert.Equal(["Hadir", "Sakit", "Cuti"], table.Columns);
        Assert.Equal([27, 0, 1], table.Rows[0].Split.Select(cell => cell.Count));
    }

    [Fact]
    public void Weeks_and_months_are_groups_in_date_order()
    {
        Assert.Equal(
            ["2026-11-30 s/d 2026-12-06", "2026-12-07 s/d 2026-12-13", "2026-12-14 s/d 2026-12-20"],
            Run(("per", "minggu")).Groups!.Rows.Select(row => row.Label));
        Assert.Equal(["2026-12"], Run(("per", "bulan")).Groups!.Rows.Select(row => row.Label));
    }

    // --- D. Charts ---

    [Fact]
    public void D1_a_pie_without_a_split_is_per_status()
    {
        var chart = Chart(("jenis", "pie"));

        Assert.Equal(ChartKind.Pie, chart.Kind);
        Assert.Equal(["Hadir", "Sakit", "Cuti"], chart.Categories);
        Assert.Equal([79, 2, 3], Assert.Single(chart.Series).Values);
    }

    [Fact]
    public void D2_a_pie_per_department_counts_the_days_present()
    {
        var (chart, note) = ChartWithNote(("per", "dept"), ("jenis", "pie"));

        Assert.Equal([27, 26, 26], Assert.Single(chart!.Series).Values);
        Assert.Contains("days present", note, StringComparison.Ordinal);
        // Each slice's share, as the model describes a pie by it (the quality test checks its percentages against these).
        Assert.Contains("- Gudang: 27 of 28 hari hadir (34% of all 79 hari hadir)", Write(Run(("per", "dept"), ("jenis", "pie"))), StringComparison.Ordinal);
    }

    [Fact]
    public void D3_a_pie_of_days_absent_per_department()
    {
        Assert.Equal([1, 2, 2], Assert.Single(Chart(("per", "dept"), ("status", "tidak hadir"), ("jenis", "pie")).Series).Values);
    }

    [Fact]
    public void D4_bars_per_employee_are_stacked_per_status()
    {
        var chart = Chart(("per", "karyawan"), ("jenis", "bar"));

        Assert.Equal("Budi Santoso (K-001)", chart.Categories[0]);
        Assert.Equal(["Hadir", "Sakit", "Cuti"], chart.Series.Select(series => series.Name));
        Assert.Equal([14, 12, 14, 12, 14, 13], chart.Series[0].Values);
    }

    [Fact]
    public void D5_late_days_per_day_of_the_week()
    {
        var chart = Chart(("per", "hari"), ("hitung", "jumlah terlambat"), ("jenis", "bar"));

        Assert.Equal(["Senin", "Selasa", "Rabu", "Kamis", "Jumat"], chart.Categories);
        Assert.Equal([0, 1, 2, 0, 0], Assert.Single(chart.Series).Values);
    }

    /// <summary>Nobody was late on 3 December; drawing the pie used to end the answer with an error.</summary>
    [Fact]
    public void A_pie_of_late_days_when_nobody_was_late_is_not_drawn_and_the_model_is_told()
    {
        var (chart, note) = ChartWithNote(("tanggal", "2026-12-03"), ("per", "dept"), ("hitung", "jumlah terlambat"), ("jenis", "pie"));

        Assert.Null(chart);
        Assert.StartsWith("No chart was drawn: every slice would be 0.", note, StringComparison.Ordinal);
    }

    [Fact]
    public void D6_a_pie_per_employee_is_drawn_per_status_and_the_model_is_told()
    {
        var (chart, note) = ChartWithNote(("per", "karyawan"), ("jenis", "pie"));

        Assert.Equal(["Hadir", "Sakit", "Cuti"], chart!.Categories);
        Assert.Contains(AttendanceFields.PieSplitByStatusNote, note, StringComparison.Ordinal);
    }

    [Fact]
    public void D6_a_status_filter_naming_every_status_does_not_narrow_the_pie()
    {
        // Measured with llama3.1:8b for "pie chart karyawan … berdasarkan status absensi" (1 of 2).
        var (chart, note) = ChartWithNote(("per", "karyawan"), ("jenis", "pie"), ("status", "hadir,sakit,cuti, tidak hadir"));

        Assert.Equal(["Hadir", "Sakit", "Cuti"], chart!.Categories);
        Assert.Equal([79, 2, 3], Assert.Single(chart.Series).Values);
        Assert.Contains(AttendanceFields.PieSplitByStatusNote, note, StringComparison.Ordinal);
        Assert.DoesNotContain("tidak hadir", chart.Title, StringComparison.Ordinal);
    }

    [Fact]
    public void D6_a_status_written_as_berdasarkan_status_does_not_narrow_the_pie()
    {
        // Measured with llama3.1:8b for "pie chart karyawan … berdasarkan status absensi" (2 of 2): status="berdasarkan status".
        var (chart, _) = ChartWithNote(("per", "karyawan"), ("jenis", "pie"), ("status", "berdasarkan status"));

        Assert.Equal(["Hadir", "Sakit", "Cuti"], chart!.Categories);
        Assert.Equal([79, 2, 3], Assert.Single(chart.Series).Values);
    }

    [Fact]
    public void D6_a_pie_of_the_share_present_per_employee_is_the_pie_per_status()
    {
        // Measured with llama3.1:8b for "pie chart karyawan … berdasarkan status absensi" (1 of 2): hitung="persen hadir"
        // drew bars, and the answer began "Maaf, saya tidak bisa menampilkan pie chart".
        var (chart, note) = ChartWithNote(("per", "karyawan"), ("jenis", "pie"), ("hitung", "persen hadir"));

        Assert.Equal(ChartKind.Pie, chart!.Kind);
        Assert.Equal(["Hadir", "Sakit", "Cuti"], chart.Categories);
        Assert.Equal([79, 2, 3], Assert.Single(chart.Series).Values);
        Assert.Contains(AttendanceFields.PieSplitByStatusNote, note, StringComparison.Ordinal);
    }

    [Fact]
    public void D7_the_share_present_per_department_as_bars()
    {
        Assert.Equal([96, 93, 93], Assert.Single(Chart(("per", "dept"), ("hitung", "persen hadir"), ("jenis", "bar")).Series).Values);
    }

    [Fact]
    public void A_pie_of_more_than_six_departments_folds_the_smallest_into_one_slice()
    {
        AttendanceRow[] rows =
        [
            .. Enumerable.Range(0, 7).SelectMany(department => Enumerable.Range(0, department + 1).Select(day => new AttendanceRow(
                new AttendanceRecord($"X-{department}", "Contoh", $"Dept {department}", new DateOnly(2026, 12, day + 1), new(7, 50), new(17, 0), AttendanceStatus.Present),
                null))),
        ];

        var (chart, _) = QueryResultChart.Build(Catalog, Run(rows, ("per", "dept"), ("jenis", "pie")), maxCategories: 40);

        Assert.Equal(ChartKind.Pie, chart!.Kind);
        Assert.Equal(["Dept 1", "Dept 2", "Dept 3", "Dept 4", "Dept 5", "Dept 6", "Lainnya (1 departemen)"], chart.Categories);
        Assert.Equal([2, 3, 4, 5, 6, 7, 1], Assert.Single(chart.Series).Values);
    }

    // --- E. Long periods, from the HR system's counts ---

    [Fact]
    public void E_the_hr_systems_counts_are_summed_per_department_and_status()
    {
        var catalog = new AttendanceSummaryFields();

        var perDepartment = Summary(catalog, ("per", "dept"), ("status", "tidak hadir"));
        var shares = Summary(catalog, ("per", "dept"), ("hitung", "persen hadir"));
        var text = QueryResultWriter.Write(catalog, Summary(catalog, ("per", "status")), Today, MaxItems);

        Assert.Equal([1, 2, 2], perDepartment.Groups!.Rows.Select(row => row.Count));
        Assert.Equal([96d, 93d, 93d], shares.Groups!.Rows.Select(row => row.Value!.Value));
        Assert.Contains("- Hadir: 79 hari (94%)", text, StringComparison.Ordinal);
    }

    [Fact]
    public void E_the_hr_systems_counts_per_department_are_split_per_status_without_names()
    {
        var catalog = new AttendanceSummaryFields();

        var lines = QueryResultWriter.Write(catalog, Summary(catalog, ("per", "dept")), Today, maxItems: 100).ReplaceLineEndings("\n").Split('\n');
        var perStatus = QueryResultWriter.Write(catalog, Summary(catalog, ("per", "status")), Today, maxItems: 100).ReplaceLineEndings("\n").Split('\n');

        Assert.Contains("- Gudang: 28 hari (34%); hadir 27; sakit 0; cuti 1", lines);
        Assert.Contains("- Hadir: 79 hari (94%)", perStatus);
    }

    [Fact]
    public void E_a_pie_of_the_hr_systems_counts_per_status()
    {
        var catalog = new AttendanceSummaryFields();

        var (chart, _) = QueryResultChart.Build(catalog, Summary(catalog, ("bulan", "2026-12"), ("jenis", "pie")), maxCategories: 40);

        Assert.Equal([79, 2, 3], Assert.Single(chart!.Series).Values);
    }

    // --- Helpers ---

    private static QueryResult<AttendanceRow> Run(params (string Name, string Value)[] arguments) => Run(DummyAttendance.Rows, arguments);

    private static QueryResult<AttendanceRow> Run(IReadOnlyList<AttendanceRow> rows, params (string Name, string Value)[] arguments)
    {
        var spec = QuerySpecReader.TryRead(Catalog, arguments.ToDictionary(argument => argument.Name, argument => argument.Value), out var error)
            ?? throw new InvalidOperationException(error);
        var result = QueryEngine.Run(Catalog, spec, rows, Today);
        return result.Error is null ? result : throw new InvalidOperationException(result.Error);
    }

    private static QueryResult<AttendanceSummaryRow> Summary(AttendanceSummaryFields catalog, params (string Name, string Value)[] arguments)
    {
        var spec = QuerySpecReader.TryRead(catalog, arguments.ToDictionary(argument => argument.Name, argument => argument.Value), out var error)
            ?? throw new InvalidOperationException(error);
        return QueryEngine.Run(catalog, spec, DummyAttendance.Summary, Today);
    }

    private static string Write(QueryResult<AttendanceRow> result) => QueryResultWriter.Write(Catalog, result, Today, MaxItems);

    private static MessageChart Chart(params (string Name, string Value)[] arguments) => ChartWithNote(arguments).Chart!;

    private static (MessageChart? Chart, string? Note) ChartWithNote(params (string Name, string Value)[] arguments) =>
        QueryResultChart.Build(Catalog, Run(arguments), maxCategories: 40);

    private static IEnumerable<string> Days(QueryResult<AttendanceRow> result) =>
        result.Rows.Select(row => string.Create(CultureInfo.InvariantCulture, $"{row.Record.Date:yyyy-MM-dd} {row.Record.EmployeeNumber} {Status(row.Record.Status)}"));

    private static IEnumerable<(string, double)> Values(QueryResult<AttendanceRow> result) =>
        result.Groups!.Rows.Select(row => (row.Label, row.Value!.Value));

    private static string Status(AttendanceStatus status) => status switch
    {
        AttendanceStatus.Present => "Hadir",
        AttendanceStatus.Sick => "Sakit",
        _ => "Cuti",
    };
}
