using System.Net;
using Microsoft.Extensions.Logging.Abstractions;
using PrivateAI.Application.Attendance;
using PrivateAI.Infrastructure.HrApi;
using PrivateAI.UnitTests.AI;

namespace PrivateAI.UnitTests.Infrastructure;

/// <summary>
/// The HTTP client for the HR system's attendance as Private AI keeps it for the day: every employee's days of a
/// period at once, or the HR system's own counts per month, department and status for long periods. Private AI filters
/// and counts itself, so nothing about an employee goes in the request. The HR JSON stays inside this adapter.
/// </summary>
public sealed class HrApiAttendanceFeedTests
{
    private static readonly Uri HrUrl = new("http://localhost:5090/");
    private static readonly DateOnly December1 = new(2026, 12, 1);
    private static readonly DateOnly December31 = new(2026, 12, 31);

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    // --- Day-by-day records ---

    [Fact]
    public async Task Every_employees_days_are_asked_for_with_the_period_only()
    {
        var handler = Replying("""{"total":0,"records":[]}""");

        await CreateFeed(handler).FetchAsync(December1, December31, Ct);

        var request = Assert.Single(handler.Requests);
        Assert.Equal(HttpMethod.Get, request.Method);
        Assert.Equal(new Uri(HrUrl, "api/attendance?from=2026-12-01&to=2026-12-31"), request.Uri);
    }

    [Fact]
    public async Task Records_are_read_by_date_then_employee_number()
    {
        var handler = Replying("""
            {"total":3,"records":[
              {"nik":"K-002","nama":"Siti Aminah","dept":"Produksi","tgl":"2026-12-03","in":null,"out":null,"status":"Sakit"},
              {"nik":"K-001","nama":"Budi Santoso","dept":"Produksi","tgl":"2026-12-02","in":"08:25","out":"17:20","status":"Hadir"},
              {"nik":"K-005","nama":"Agus Setiawan","dept":"Gudang","tgl":"2026-12-02","in":"07:55","out":null,"status":"Hadir"}
            ]}
            """);

        var records = await CreateFeed(handler).FetchAsync(December1, December31, Ct);

        Assert.Equal(
            [
                new AttendanceRecord("K-001", "Budi Santoso", "Produksi", new(2026, 12, 2), new(8, 25), new(17, 20), AttendanceStatus.Present),
                new AttendanceRecord("K-005", "Agus Setiawan", "Gudang", new(2026, 12, 2), new(7, 55), null, AttendanceStatus.Present),
                new AttendanceRecord("K-002", "Siti Aminah", "Produksi", new(2026, 12, 3), null, null, AttendanceStatus.Sick),
            ],
            records);
    }

    [Theory]
    [InlineData("not json")]
    [InlineData("{}")]
    [InlineData("""{"records":[null]}""")]
    [InlineData("""{"records":[{"nik":"K-001","nama":"Budi","dept":"Produksi","tgl":"2026-12-02","in":"07:50","out":"17:00","status":"Izin"}]}""")]
    public async Task An_answer_that_is_not_an_attendance_list_is_failed(string body)
    {
        var error = await Assert.ThrowsAsync<AttendanceSourceException>(() => CreateFeed(Replying(body)).FetchAsync(December1, December31, Ct));

        Assert.Equal(AttendanceSourceError.Failed, error.Error);
    }

    // --- Counts per month, department and status ---

    [Fact]
    public async Task The_summary_is_asked_for_with_the_period_only()
    {
        var handler = Replying("""{"from":"2026-01-01","to":"2026-12-31","rows":[]}""");

        await CreateFeed(handler).FetchSummaryAsync(new(2026, 1, 1), December31, Ct);

        Assert.Equal(new Uri(HrUrl, "api/attendance/summary?from=2026-01-01&to=2026-12-31"), Assert.Single(handler.Requests).Uri);
    }

    [Fact]
    public async Task Summary_rows_are_read_with_their_month_as_its_first_day()
    {
        var handler = Replying("""
            {"from":"2026-11-01","to":"2026-12-31","rows":[
              {"bulan":"2026-11","dept":"Gudang","status":"Hadir","jumlahHari":40},
              {"bulan":"2026-12","dept":"Produksi","status":"Sakit","jumlahHari":2},
              {"bulan":"2026-12","dept":"Quality Control","status":"Cuti","jumlahHari":2}
            ]}
            """);

        var rows = await CreateFeed(handler).FetchSummaryAsync(new(2026, 11, 1), December31, Ct);

        Assert.Equal(
            [
                new AttendanceSummaryRow(new(2026, 11, 1), "Gudang", AttendanceStatus.Present, 40),
                new AttendanceSummaryRow(December1, "Produksi", AttendanceStatus.Sick, 2),
                new AttendanceSummaryRow(December1, "Quality Control", AttendanceStatus.Leave, 2),
            ],
            rows);
    }

    [Theory]
    [InlineData("not json")]
    [InlineData("{}")]
    [InlineData("""{"rows":null}""")]
    [InlineData("""{"rows":[null]}""")]
    [InlineData("""{"rows":[{"dept":"Gudang","status":"Hadir","jumlahHari":1}]}""")]
    [InlineData("""{"rows":[{"bulan":"2026-12","status":"Hadir","jumlahHari":1}]}""")]
    [InlineData("""{"rows":[{"bulan":"2026-12","dept":"Gudang","jumlahHari":1}]}""")]
    [InlineData("""{"rows":[{"bulan":"2026-12","dept":"Gudang","status":"Hadir"}]}""")]
    [InlineData("""{"rows":[{"bulan":"12-2026","dept":"Gudang","status":"Hadir","jumlahHari":1}]}""")]
    [InlineData("""{"rows":[{"bulan":"2026-12","dept":"Gudang","status":"Izin","jumlahHari":1}]}""")]
    [InlineData("""{"rows":[{"bulan":"2026-12","dept":"Gudang","status":"Hadir","jumlahHari":-1}]}""")]
    public async Task An_answer_that_is_not_a_summary_is_failed(string body)
    {
        var error = await Assert.ThrowsAsync<AttendanceSourceException>(() => CreateFeed(Replying(body)).FetchSummaryAsync(December1, December31, Ct));

        Assert.Equal(AttendanceSourceError.Failed, error.Error);
    }

    // --- Failures ---

    [Fact]
    public async Task An_unreachable_hr_api_is_unavailable()
    {
        var feed = CreateFeed(FakeHttpMessageHandler.Throwing(new HttpRequestException("refused")));

        var records = await Assert.ThrowsAsync<AttendanceSourceException>(() => feed.FetchAsync(December1, December31, Ct));
        var summary = await Assert.ThrowsAsync<AttendanceSourceException>(() => feed.FetchSummaryAsync(December1, December31, Ct));

        Assert.Equal(AttendanceSourceError.Unavailable, records.Error);
        Assert.Equal(AttendanceSourceError.Unavailable, summary.Error);
    }

    [Fact]
    public async Task An_error_status_is_failed()
    {
        var error = await Assert.ThrowsAsync<AttendanceSourceException>(
            () => CreateFeed(FakeHttpMessageHandler.Returning(HttpStatusCode.NotFound, "")).FetchSummaryAsync(December1, December31, Ct));

        Assert.Equal(AttendanceSourceError.Failed, error.Error);
        Assert.Contains("HTTP 404", error.Message, StringComparison.Ordinal);
    }

    private static FakeHttpMessageHandler Replying(string body) => FakeHttpMessageHandler.Returning(HttpStatusCode.OK, body);

    private static HrApiAttendanceFeed CreateFeed(FakeHttpMessageHandler handler) =>
        new(new HttpClient(handler) { BaseAddress = HrUrl }, NullLogger<HrApiAttendanceFeed>.Instance);
}
