using System.Globalization;
using Microsoft.Extensions.Logging;
using PrivateAI.Application.Attendance;

namespace PrivateAI.Infrastructure.HrApi;

/// <summary>
/// <see cref="IAttendanceFeed"/> backed by the HR system's GET api/attendance (every employee's days of a period) and
/// GET api/attendance/summary (days per month, department and status). Only the period is sent. The HR field names,
/// formats and status words are known only here.
/// </summary>
/// <remarks>
/// Failures are logged here, without employee data, as the attendance tools may answer from an earlier copy instead and
/// the failure would otherwise go unseen. Nothing that identifies an employee is logged or put in an error message:
/// the records are personal data, and sick days are health data.
/// </remarks>
internal sealed partial class HrApiAttendanceFeed(HttpClient httpClient, ILogger<HrApiAttendanceFeed> logger) : IAttendanceFeed
{
    private const string AttendancePath = "api/attendance";
    private const string SummaryPath = "api/attendance/summary";
    private const string DateFormat = "yyyy-MM-dd";
    private const string MonthFormat = "yyyy-MM";
    private const string TimeFormat = "HH:mm";

    private static readonly Dictionary<string, AttendanceStatus> Statuses = new(StringComparer.OrdinalIgnoreCase)
    {
        ["Hadir"] = AttendanceStatus.Present,
        ["Sakit"] = AttendanceStatus.Sick,
        ["Cuti"] = AttendanceStatus.Leave,
    };

    public async Task<IReadOnlyList<AttendanceRecord>> FetchAsync(DateOnly first, DateOnly last, CancellationToken cancellationToken)
    {
        try
        {
            var body = await HrApiHttp.GetAsync<HrAttendanceList>(httpClient, Period(AttendancePath, first, last), cancellationToken);
            var records = body.Records ?? throw Unreadable("attendance", "it has no \"records\" list");
            IReadOnlyList<AttendanceRecord> result =
            [
                .. records.Select(FromHr).OrderBy(record => record.Date).ThenBy(record => record.EmployeeNumber, StringComparer.Ordinal),
            ];
            LogAttendanceFetched(logger, result.Count);
            return result;
        }
        catch (AttendanceSourceException exception)
        {
            LogAttendanceFailed(logger, exception.Error, exception);
            throw;
        }
    }

    public async Task<IReadOnlyList<AttendanceSummaryRow>> FetchSummaryAsync(DateOnly first, DateOnly last, CancellationToken cancellationToken)
    {
        try
        {
            var body = await HrApiHttp.GetAsync<HrAttendanceSummary>(httpClient, Period(SummaryPath, first, last), cancellationToken);
            var rows = body.Rows ?? throw Unreadable("an attendance summary", "it has no \"rows\" list");
            IReadOnlyList<AttendanceSummaryRow> result = [.. rows.Select(FromHr)];
            LogSummaryFetched(logger, result.Count);
            return result;
        }
        catch (AttendanceSourceException exception)
        {
            LogAttendanceFailed(logger, exception.Error, exception);
            throw;
        }
    }

    /// <summary>One record of GET api/attendance.</summary>
    private static AttendanceRecord FromHr(HrAttendanceRecord? record)
    {
        if (record is not { Nik: { } nik, Nama: { } name, Dept: { } department, Tgl: { } date, Status: { } status })
        {
            throw Unreadable("attendance", "a record misses nik, nama, dept, tgl or status");
        }

        return new AttendanceRecord(
            nik,
            name,
            department,
            DateOnly.TryParseExact(date, DateFormat, CultureInfo.InvariantCulture, DateTimeStyles.None, out var day)
                ? day
                : throw Unreadable("attendance", $"a date is not {DateFormat}"),
            ParseTime(record.In),
            ParseTime(record.Out),
            ParseStatus(status, "attendance"));
    }

    private static AttendanceSummaryRow FromHr(HrAttendanceSummaryRow? row)
    {
        const string What = "an attendance summary";
        if (row is not { Bulan: { } month, Dept: { } department, Status: { } status, JumlahHari: { } days })
        {
            throw Unreadable(What, "a row misses bulan, dept, status or jumlahHari");
        }

        if (!DateOnly.TryParseExact(month, MonthFormat, CultureInfo.InvariantCulture, DateTimeStyles.None, out var firstDay))
        {
            throw Unreadable(What, $"a month is not {MonthFormat}");
        }

        return days < 0
            ? throw Unreadable(What, "a number of days is negative")
            : new AttendanceSummaryRow(firstDay, department, ParseStatus(status, What), days);
    }

    private static string Period(string path, DateOnly first, DateOnly last) =>
        HrApiHttp.Query(
            path,
            ("from", first.ToString(DateFormat, CultureInfo.InvariantCulture)),
            ("to", last.ToString(DateFormat, CultureInfo.InvariantCulture)));

    private static TimeOnly? ParseTime(string? time) =>
        time is null ? null
        : TimeOnly.TryParseExact(time, TimeFormat, CultureInfo.InvariantCulture, DateTimeStyles.None, out var parsed) ? parsed
        : throw Unreadable("attendance", $"a time is not {TimeFormat}");

    private static AttendanceStatus ParseStatus(string status, string what) =>
        Statuses.TryGetValue(status, out var known)
            ? known
            : throw Unreadable(what, $"the status \"{status}\" is not one of {string.Join(", ", Statuses.Keys)}");

    private static AttendanceSourceException Unreadable(string what, string reason) =>
        new(AttendanceSourceError.Failed, $"The HR API answered with {what} that cannot be read: {reason}.");

    [LoggerMessage(Level = LogLevel.Information, Message = "HR API returned {RecordCount} attendance records")]
    private static partial void LogAttendanceFetched(ILogger logger, int recordCount);

    [LoggerMessage(Level = LogLevel.Information, Message = "HR API returned {RowCount} attendance summary rows")]
    private static partial void LogSummaryFetched(ILogger logger, int rowCount);

    [LoggerMessage(Level = LogLevel.Warning, Message = "HR API attendance could not be fetched ({Error})")]
    private static partial void LogAttendanceFailed(ILogger logger, AttendanceSourceError error, Exception exception);
}
