using PrivateAI.Sources.Attendance;
using PrivateAI.Sources.Connectors;
using PrivateAI.Sources.Connectors.Rest;
using PrivateAI.UnitTests.Application.Connectors.Rest;

namespace PrivateAI.UnitTests.Application.Attendance;

/// <summary>The fake HR system as its REST API gives it, for the connector files; down when the feeds are.</summary>
/// <param name="attendance"><c>null</c> for an HR system without attendance.</param>
internal sealed class HrRows(FakeEmployeeFeed employees, FakeAttendanceFeed? attendance = null) : IRestRowFeed
{
    public async Task<FetchedRows> FetchAllAsync(
        RestConnectorDefinition definition, RestData data, (DateOnly First, DateOnly Last)? period, CancellationToken cancellationToken)
    {
        try
        {
            IEnumerable<RestRow> rows = data.Path switch
            {
                "api/employees" => (await employees.FetchAllAsync(cancellationToken)).Select(Row),
                "api/attendance" => (await attendance!.FetchAsync(period!.Value.First, period.Value.Last, cancellationToken)).Select(Row),
                "api/attendance/summary" => (await attendance!.FetchSummaryAsync(period!.Value.First, period.Value.Last, cancellationToken)).Select(Row),
                _ => throw new InvalidOperationException($"The fake HR system has no {data.Path}."),
            };
            return new FetchedRows([.. rows], PageCount: 1);
        }
        catch (AttendanceSourceException exception)
        {
            throw new RemoteToolServerException(RemoteToolServerError.Unreachable, exception.Message);
        }
    }

    public static RestRow Row(Employee employee) => FakePeriodFeed.Row(
        ("nik", employee.EmployeeNumber), ("nama", employee.Name), ("dept", employee.Department), ("lulusan", employee.Education), ("alamat", employee.Address),
        ("kota", employee.City), ("pendidikan", employee.EducationLevel), ("tglMasuk", employee.JoinDate), ("tglLahir", employee.BirthDate));

    public static RestRow Row(AttendanceRecord record) => FakePeriodFeed.Row(
        ("nik", record.EmployeeNumber), ("nama", record.EmployeeName), ("dept", record.Department), ("tgl", record.Date),
        ("in", record.ClockIn), ("out", record.ClockOut), ("status", Status(record.Status)));

    public static RestRow Row(AttendanceSummaryRow row) => FakePeriodFeed.Row(
        ("bulan", RestFields.Month(row.Month)), ("dept", row.Department), ("status", Status(row.Status)), ("jumlahHari", row.Days));

    private static string Status(AttendanceStatus status) => status switch
    {
        AttendanceStatus.Present => "Hadir",
        AttendanceStatus.Sick => "Sakit",
        _ => "Cuti",
    };
}
