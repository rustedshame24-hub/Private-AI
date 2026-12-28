using System.Globalization;
using PrivateAI.Sources.Attendance;
using PrivateAI.Sources.Connectors;
using PrivateAI.Sources.Connectors.Rest;
using PrivateAI.Sources.Snapshots;
using PrivateAI.Infrastructure.Snapshots;
using PrivateAI.UnitTests.Application.Connectors.Rest;

namespace PrivateAI.UnitTests.Application.Attendance;

/// <summary>
/// The days, counts and employees that the attendance file gives are those <see cref="AttendanceService"/> gives, from the same
/// calls to the HR system, over two days with the HR system up and down.
/// </summary>
public sealed class AttendanceDataFromFileTests
{
    private static readonly DateTimeOffset Sunday = new(2026, 12, 20, 12, 0, 0, TimeSpan.Zero);

    private static readonly string[] Periods =
    [
        "2026-12-01 2026-12-18", "2026-12-01 2026-12-31", "2026-12-20 2026-12-20", "2026-11-25 2026-12-03", "2026-10-01 2026-12-31", "2027-01-01 2027-01-31",
        "2026-12-15 2027-02-03", "2026-09-01 2026-12-31", "2026-01-15 2026-12-10", "2026-09-01 2027-02-28", "2025-01-01 2026-12-31", "2024-12-01 2026-12-31",
    ];

    private readonly FixedTimeProvider _clock = new(Sunday);

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task The_file_gives_the_same_rows_from_the_same_calls_as_the_code()
    {
        var (codeHr, codeStaff) = Hr();
        var (fileHr, fileStaff) = Hr();
        var service = new AttendanceService(
            codeHr, codeStaff, new SnapshotCache(new InMemorySnapshotStore(), new SnapshotOptions(), _clock), new AttendanceOptions(), new RecordingConnectorCallLog(), _clock);
        var definition = AttendanceFile.Definition with { FailurePolicy = new ConnectorFailurePolicy(Retries: 0, FailuresBeforePause: 1000, Pause: TimeSpan.Zero) };
        var rows = new RestPeriodRows(definition, AttendanceFile.Connection(fileHr, fileStaff, _clock, definition), _clock);

        var compared = 0;
        foreach (var (days, isDown) in new[] { (0, false), (0, true), (1, true), (2, false) })
        {
            _clock.Now = Sunday.AddDays(days);
            codeHr.Failure = codeStaff.Failure = fileHr.Failure = fileStaff.Failure = isDown ? new AttendanceSourceException("down") : null;
            foreach (var period in Periods)
            {
                foreach (var withEmployees in new[] { false, true })
                {
                    var (first, last) = (Day(period[..10]), Day(period[11..]));
                    Assert.Equal(await FromCodeAsync(service, first, last, withEmployees), await FromFileAsync(rows, first, last, withEmployees));
                    compared++;
                }
            }
        }

        Assert.Equal(4 * 2 * Periods.Length, compared);
        Assert.Equal(codeHr.Fetches.Order(), fileHr.Fetches.Order());
        Assert.Equal(codeHr.SummaryFetches.Order(), fileHr.SummaryFetches.Order());
        Assert.Equal(codeStaff.Fetches, fileStaff.Fetches);
    }

    private static async Task<string> FromCodeAsync(AttendanceService service, DateOnly first, DateOnly last, bool withEmployees)
    {
        try
        {
            switch (service.Kind(first, last))
            {
                case AttendancePeriodKind.Rows:
                    var rows = await service.RowsAsync(first, last, withEmployees, Ct);
                    return Text("rows", rows.DataAsOf, rows.DataThrough, rows.Rows.Select(row => Row(HrRows.Row(row.Record), row.Employee is { } employee ? HrRows.Row(employee) : null)));
                case AttendancePeriodKind.Summary:
                    var summary = await service.SummaryAsync(first, last, Ct);
                    return Text("counts", summary.DataAsOf, null, summary.Rows.Select(row => Count(HrRows.Row(row))));
                default:
                    return "too long";
            }
        }
        catch (AttendanceSourceException)
        {
            return "failed";
        }
    }

    private static async Task<string> FromFileAsync(RestPeriodRows rows, DateOnly first, DateOnly last, bool withEmployees)
    {
        try
        {
            switch (rows.SourceOf(first, last))
            {
                case PeriodSource.Rows:
                    var found = await rows.RowsAsync(first, last, withEmployees, Ct);
                    return Text("rows", found.DataAsOf, found.DataThrough, found.Rows.Select(row => Row(row, row.Joined)));
                case PeriodSource.Counts:
                    var counts = await rows.CountsAsync(first, last, Ct);
                    return Text("counts", counts.DataAsOf, counts.DataThrough, counts.Rows.Select(Count));
                default:
                    return "too long";
            }
        }
        catch (RemoteToolServerException)
        {
            return "failed";
        }
    }

    private static string Text(string kind, DateOnly? asOf, DateOnly? through, IEnumerable<string> rows) =>
        $"{kind}, as of {asOf:yyyy-MM-dd}, through {through:yyyy-MM-dd}:\n{string.Join('\n', rows.Order(StringComparer.Ordinal))}";

    private static string Row(RestRow row, RestRow? employee) => string.Create(CultureInfo.InvariantCulture,
        $"{row.Date("tgl"):yyyy-MM-dd} {row.Text("nik")} {row.Text("nama")} {row.Text("dept")} {row.Time("in"):HH:mm} {row.Time("out"):HH:mm} {row.Text("status")} | " +
        $"{employee?.Text("pendidikan")} {employee?.Text("kota")} {employee?.Text("lulusan")} {employee?.Date("tglLahir"):yyyy-MM-dd} {employee?.Date("tglMasuk"):yyyy-MM-dd}");

    private static string Count(RestRow row) => $"{row.Text("bulan")} {row.Text("dept")} {row.Text("status")} {row.Number("jumlahHari")}";

    private static DateOnly Day(string day) => DateOnly.ParseExact(day, "yyyy-MM-dd", CultureInfo.InvariantCulture);

    /// <summary>December of the dummy HR system, a day in November, today, someone who is not an employee, and counts of two months.</summary>
    private static (FakeAttendanceFeed, FakeEmployeeFeed) Hr()
    {
        var hr = new FakeAttendanceFeed();
        hr.Records.AddRange(DummyAttendance.Records);
        hr.Records.AddRange(
        [
            new("K-001", "Budi Santoso", "Produksi", new(2026, 11, 30), new(7, 50), new(17, 0), AttendanceStatus.Present),
            new("K-999", "Tamu Magang", "Gudang", new(2026, 12, 4), new(7, 50), new(17, 0), AttendanceStatus.Present),
            People.Budi(20),
            People.Budi(21),
        ]);
        hr.Summary.AddRange(DummyAttendance.Summary);
        hr.Summary.Add(new(new(2026, 3, 1), "Gudang", AttendanceStatus.Present, 40));
        var staff = new FakeEmployeeFeed();
        staff.Employees.AddRange(Employees.All);
        return (hr, staff);
    }
}
