using System.Globalization;
using Microsoft.Extensions.Logging;
using PrivateAI.Application.Attendance;

namespace PrivateAI.Infrastructure.HrApi;

/// <summary>
/// <see cref="IAttendanceSource"/> backed by the HR system's GET api/attendance (today the dummy in mocks/MockHrApi).
/// The HR field names, formats and status words are known only here; the employees come from <see cref="HrApiEmployeeFeed"/>.
/// </summary>
/// <remarks>
/// Nothing that identifies an employee is logged or put in an error message: the lookup and the records are
/// personal data, and sick days are health data.
/// </remarks>
internal sealed partial class HrApiAttendanceSource(HttpClient httpClient, ILogger<HrApiAttendanceSource> logger)
    : IAttendanceSource
{
    private const string AttendancePath = "api/attendance";
    private const string DateFormat = "yyyy-MM-dd";
    private const string TimeFormat = "HH:mm";

    private static readonly Dictionary<string, AttendanceStatus> Statuses = new(StringComparer.OrdinalIgnoreCase)
    {
        ["Hadir"] = AttendanceStatus.Present,
        ["Sakit"] = AttendanceStatus.Sick,
        ["Cuti"] = AttendanceStatus.Leave,
    };

    public async Task<IReadOnlyList<AttendanceRecord>> FindAsync(AttendanceLookup lookup, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(lookup);

        var body = await HrApiHttp.GetAsync<HrAttendanceList>(httpClient, ToQuery(lookup), cancellationToken);
        var records = body.Records ?? throw Unreadable("it has no \"records\" list");
        IReadOnlyList<AttendanceRecord> result =
        [
            .. records.Select(FromHr).OrderBy(record => record.Date).ThenBy(record => record.EmployeeNumber, StringComparer.Ordinal),
        ];

        LogAttendanceFetched(logger, result.Count);
        return result;
    }

    private static string ToQuery(AttendanceLookup lookup) =>
        HrApiHttp.Query(
            AttendancePath,
            ("nik", lookup.EmployeeNumber),
            ("nama", lookup.EmployeeName),
            ("dept", lookup.Department),
            ("from", lookup.From.ToString(DateFormat, CultureInfo.InvariantCulture)),
            ("to", lookup.To.ToString(DateFormat, CultureInfo.InvariantCulture)));

    private static AttendanceRecord FromHr(HrAttendanceRecord? record)
    {
        if (record is not { Nik: { } nik, Nama: { } name, Dept: { } department, Tgl: { } date, Status: { } status })
        {
            throw Unreadable("a record misses nik, nama, dept, tgl or status");
        }

        return new AttendanceRecord(
            nik,
            name,
            department,
            DateOnly.TryParseExact(date, DateFormat, CultureInfo.InvariantCulture, DateTimeStyles.None, out var day)
                ? day
                : throw Unreadable($"a date is not {DateFormat}"),
            ParseTime(record.In),
            ParseTime(record.Out),
            Statuses.TryGetValue(status, out var known)
                ? known
                : throw Unreadable($"the status \"{status}\" is not one of {string.Join(", ", Statuses.Keys)}"));
    }

    private static TimeOnly? ParseTime(string? time) =>
        time is null ? null
        : TimeOnly.TryParseExact(time, TimeFormat, CultureInfo.InvariantCulture, DateTimeStyles.None, out var parsed) ? parsed
        : throw Unreadable($"a time is not {TimeFormat}");

    private static AttendanceSourceException Unreadable(string reason) =>
        new(AttendanceSourceError.Failed, $"The HR API answered with attendance that cannot be read: {reason}.");

    [LoggerMessage(Level = LogLevel.Information, Message = "HR API returned {RecordCount} attendance records")]
    private static partial void LogAttendanceFetched(ILogger logger, int recordCount);
}
