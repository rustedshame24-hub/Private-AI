using System.Globalization;
using PrivateAI.Infrastructure.Snapshots;
using PrivateAI.Sources.Attendance;
using PrivateAI.Sources.Snapshots;
using Staff = PrivateAI.UnitTests.Application.Attendance.Employees;

namespace PrivateAI.UnitTests.Application.Attendance;

/// <summary>
/// Where the attendance tools get their data: whole months of every employee's days, kept for the day, for periods up
/// to three months; the HR system's own counts per month, department and status for longer ones. Today is Sunday
/// 20 December 2026; the data is fictional.
/// </summary>
public sealed class AttendanceServiceTests
{
    // Midday UTC, so the local date is 2026-12-20 in every time zone from UTC-11 to UTC+11.
    private static readonly DateTimeOffset Sunday = new(2026, 12, 20, 12, 0, 0, TimeSpan.Zero);

    private readonly FakeAttendanceFeed _hr = new();
    private readonly FakeEmployeeFeed _employees = new();
    private readonly AttendanceOptions _options = new();
    private readonly FixedTimeProvider _clock = new(Sunday);
    private readonly InMemorySnapshotStore _store = new();

    public AttendanceServiceTests()
    {
        _employees.Employees.AddRange(Staff.All);
        _hr.Records.AddRange(
        [
            People.Budi(2, clockIn: "08:25"),
            People.Siti(3, AttendanceStatus.Sick),
            People.Agus(18),
            People.Budi(20),
            new AttendanceRecord("K-001", "Budi Santoso", "Produksi", new(2026, 11, 30), new(7, 50), new(17, 0), AttendanceStatus.Present),
        ]);
    }

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    // --- Which data a period is answered from ---

    [Theory]
    [InlineData("2026-12-01", "2026-12-18", AttendancePeriodKind.Rows)]
    [InlineData("2026-10-01", "2026-12-31", AttendancePeriodKind.Rows)]
    [InlineData("2026-10-15", "2027-01-14", AttendancePeriodKind.Summary)]
    [InlineData("2026-09-01", "2026-12-31", AttendancePeriodKind.Summary)]
    [InlineData("2025-01-01", "2026-12-31", AttendancePeriodKind.Summary)]
    [InlineData("2024-12-01", "2026-12-31", AttendancePeriodKind.TooLong)]
    public void Up_to_three_months_are_answered_from_the_days_and_longer_periods_from_the_hr_counts(string first, string last, AttendancePeriodKind kind) =>
        Assert.Equal(kind, CreateService().Kind(DateOnly.Parse(first, CultureInfo.InvariantCulture), DateOnly.Parse(last, CultureInfo.InvariantCulture)));

    [Fact]
    public void The_month_limits_come_from_the_settings()
    {
        _options.SummaryFromMonths = 2;
        _options.MaxRangeMonths = 3;
        var service = CreateService();

        Assert.Equal(AttendancePeriodKind.Rows, service.Kind(new(2026, 12, 1), new(2026, 12, 31)));
        Assert.Equal(AttendancePeriodKind.Summary, service.Kind(new(2026, 11, 1), new(2026, 12, 31)));
        Assert.Equal(AttendancePeriodKind.TooLong, service.Kind(new(2026, 9, 1), new(2026, 12, 31)));
    }

    // --- Every employee's days ---

    [Fact]
    public async Task A_period_within_one_month_asks_the_hr_system_for_that_whole_month()
    {
        var rows = await CreateService().RowsAsync(new(2026, 12, 1), new(2026, 12, 18), withEmployees: false, Ct);

        Assert.Equal([(new DateOnly(2026, 12, 1), new DateOnly(2026, 12, 31))], _hr.Fetches);
        Assert.Equal([2, 3, 18], rows.Rows.Select(row => row.Record.Date.Day));
    }

    [Fact]
    public async Task A_period_over_two_months_asks_for_each_month_and_keeps_only_its_days_in_date_order()
    {
        var rows = await CreateService().RowsAsync(new(2026, 11, 25), new(2026, 12, 3), withEmployees: false, Ct);

        Assert.Equal(
            [(new DateOnly(2026, 11, 1), new DateOnly(2026, 11, 30)), (new DateOnly(2026, 12, 1), new DateOnly(2026, 12, 31))],
            _hr.Fetches.Order());
        Assert.Equal(["2026-11-30 K-001", "2026-12-02 K-001", "2026-12-03 K-002"], rows.Rows.Select(row => $"{row.Record.Date:yyyy-MM-dd} {row.Record.EmployeeNumber}"));
    }

    [Fact]
    public async Task Later_questions_the_same_day_use_the_kept_month_and_the_next_day_asks_again()
    {
        var service = CreateService();
        await service.RowsAsync(new(2026, 12, 1), new(2026, 12, 18), withEmployees: false, Ct);
        await service.RowsAsync(new(2026, 12, 7), new(2026, 12, 11), withEmployees: false, Ct);

        _clock.Now = Sunday.AddDays(1);
        await service.RowsAsync(new(2026, 12, 7), new(2026, 12, 11), withEmployees: false, Ct);

        Assert.Equal(2, _hr.Fetches.Count);
    }

    [Fact]
    public async Task Days_from_the_day_the_data_was_fetched_are_left_out_as_they_are_not_complete_yet()
    {
        var service = CreateService();

        var reachingToday = await service.RowsAsync(new(2026, 12, 1), new(2026, 12, 31), withEmployees: false, Ct);
        var before = await service.RowsAsync(new(2026, 12, 1), new(2026, 12, 18), withEmployees: false, Ct);

        Assert.DoesNotContain(reachingToday.Rows, row => row.Record.Date == new DateOnly(2026, 12, 20));
        Assert.Equal(new DateOnly(2026, 12, 19), reachingToday.DataThrough);
        Assert.Null(before.DataThrough);
    }

    [Fact]
    public async Task A_month_that_has_not_begun_is_not_asked_for()
    {
        var rows = await CreateService().RowsAsync(new(2027, 1, 1), new(2027, 1, 31), withEmployees: false, Ct);

        Assert.Empty(_hr.Fetches);
        Assert.Empty(rows.Rows);
        Assert.Equal(new DateOnly(2026, 12, 19), rows.DataThrough);
    }

    [Fact]
    public async Task When_the_hr_system_is_down_the_earlier_copy_is_used_and_says_from_which_day_it_is()
    {
        var service = CreateService();
        await service.RowsAsync(new(2026, 12, 1), new(2026, 12, 18), withEmployees: false, Ct);
        _clock.Now = Sunday.AddDays(1);
        _hr.Failure = new AttendanceSourceException(AttendanceSourceError.Unavailable, "down");

        var rows = await service.RowsAsync(new(2026, 12, 1), new(2026, 12, 31), withEmployees: false, Ct);

        Assert.Equal([2, 3, 18], rows.Rows.Select(row => row.Record.Date.Day));
        Assert.Equal(new DateOnly(2026, 12, 20), rows.DataAsOf);
        Assert.Equal(new DateOnly(2026, 12, 19), rows.DataThrough);
    }

    [Fact]
    public async Task Without_an_earlier_copy_an_hr_outage_is_passed_on()
    {
        _hr.Failure = new AttendanceSourceException(AttendanceSourceError.Unavailable, "down");

        await Assert.ThrowsAsync<AttendanceSourceException>(
            () => CreateService().RowsAsync(new(2026, 12, 1), new(2026, 12, 18), withEmployees: false, Ct));
    }

    [Fact]
    public async Task Employee_details_are_joined_by_employee_number_when_asked_for()
    {
        _hr.Records.Add(new AttendanceRecord("K-999", "Tamu Magang", "Gudang", new(2026, 12, 4), new(7, 50), new(17, 0), AttendanceStatus.Present));

        var rows = await CreateService().RowsAsync(new(2026, 12, 1), new(2026, 12, 18), withEmployees: true, Ct);

        Assert.Equal(Staff.Budi, rows.Rows.Single(row => row.Record.EmployeeNumber == "K-001").Employee);
        Assert.Equal(Staff.Siti, rows.Rows.Single(row => row.Record.EmployeeNumber == "K-002").Employee);
        Assert.Null(rows.Rows.Single(row => row.Record.EmployeeNumber == "K-999").Employee);
    }

    [Fact]
    public async Task Employee_data_is_not_fetched_when_the_question_needs_none()
    {
        var rows = await CreateService().RowsAsync(new(2026, 12, 1), new(2026, 12, 18), withEmployees: false, Ct);

        Assert.Equal(0, _employees.Fetches);
        Assert.All(rows.Rows, row => Assert.Null(row.Employee));
    }

    [Fact]
    public async Task An_earlier_copy_of_the_employees_also_says_from_which_day_it_is()
    {
        var service = CreateService();
        await service.RowsAsync(new(2026, 12, 1), new(2026, 12, 18), withEmployees: true, Ct);
        _clock.Now = Sunday.AddDays(1);
        _employees.Failure = new AttendanceSourceException(AttendanceSourceError.Unavailable, "down");

        var rows = await service.RowsAsync(new(2026, 12, 1), new(2026, 12, 18), withEmployees: true, Ct);

        Assert.Equal(new DateOnly(2026, 12, 20), rows.DataAsOf);
        Assert.Equal(Staff.Budi, rows.Rows[0].Employee);
    }

    // --- The HR system's counts, for long periods ---

    [Fact]
    public async Task A_year_asks_the_hr_system_for_the_counts_of_each_whole_month_in_month_order()
    {
        _hr.Summary.AddRange(
        [
            new AttendanceSummaryRow(new(2026, 12, 1), "Gudang", AttendanceStatus.Present, 27),
            new AttendanceSummaryRow(new(2026, 3, 1), "Gudang", AttendanceStatus.Present, 40),
        ]);

        var summary = await CreateService().SummaryAsync(new(2026, 1, 1), new(2026, 12, 31), Ct);

        Assert.Equal(Enumerable.Range(1, 12).Select(month => (new DateOnly(2026, month, 1), new DateOnly(2026, month, 1).AddMonths(1).AddDays(-1))), _hr.SummaryFetches.Order());
        Assert.Equal([3, 12], summary.Rows.Select(row => row.Month.Month));
        Assert.Equal((new DateOnly(2026, 1, 1), new DateOnly(2026, 12, 1)), (summary.FirstMonth, summary.LastMonth));
        Assert.Empty(_hr.Fetches);
    }

    [Fact]
    public async Task Part_of_a_month_is_counted_as_the_whole_month()
    {
        var summary = await CreateService().SummaryAsync(new(2026, 1, 15), new(2026, 6, 10), Ct);

        Assert.Equal((new DateOnly(2026, 1, 1), new DateOnly(2026, 6, 1)), (summary.FirstMonth, summary.LastMonth));
        Assert.Equal((new DateOnly(2026, 1, 1), new DateOnly(2026, 1, 31)), _hr.SummaryFetches.Order().First());
        Assert.Equal((new DateOnly(2026, 6, 1), new DateOnly(2026, 6, 30)), _hr.SummaryFetches.Order().Last());
    }

    [Fact]
    public async Task Months_that_have_not_begun_are_not_asked_for_and_the_counts_are_kept_for_the_day()
    {
        var service = CreateService();

        await service.SummaryAsync(new(2026, 9, 1), new(2027, 2, 28), Ct);
        await service.SummaryAsync(new(2026, 9, 1), new(2026, 12, 31), Ct);

        Assert.Equal([9, 10, 11, 12], _hr.SummaryFetches.Select(fetch => fetch.First.Month).Order());
    }

    [Fact]
    public async Task Earlier_counts_are_used_when_the_hr_system_is_down()
    {
        _hr.Summary.Add(new AttendanceSummaryRow(new(2026, 12, 1), "Gudang", AttendanceStatus.Present, 27));
        var service = CreateService();
        await service.SummaryAsync(new(2026, 9, 1), new(2026, 12, 31), Ct);
        _clock.Now = Sunday.AddDays(1);
        _hr.Failure = new AttendanceSourceException(AttendanceSourceError.Unavailable, "down");

        var summary = await service.SummaryAsync(new(2026, 9, 1), new(2026, 12, 31), Ct);

        Assert.Equal(27, Assert.Single(summary.Rows).Days);
        Assert.Equal(new DateOnly(2026, 12, 20), summary.DataAsOf);
    }

    private AttendanceService CreateService() =>
        new(_hr, _employees, new SnapshotCache(_store, new SnapshotOptions(), _clock), _options, new RecordingConnectorCallLog(), _clock);
}
