using System.Globalization;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.Extensions.Logging;
using PrivateAI.Application.Attendance;

namespace PrivateAI.Infrastructure.HrApi;

/// <summary>
/// <see cref="IAttendanceSource"/> backed by the HR system's GET api/attendance and GET api/employees (today the
/// dummy in mocks/MockHrApi). The HR field names, formats and status words are known only here.
/// </summary>
/// <remarks>
/// Nothing that identifies an employee is logged or put in an error message: the lookup and the records are
/// personal data, and sick days are health data.
/// </remarks>
internal sealed partial class HrApiAttendanceSource(HttpClient httpClient, ILogger<HrApiAttendanceSource> logger)
    : IAttendanceSource
{
    private const string AttendancePath = "api/attendance";
    private const string EmployeesPath = "api/employees";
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

        var body = await GetAsync<HrAttendanceList>(ToQuery(lookup), cancellationToken);
        var records = body.Records ?? throw Unreadable("it has no \"records\" list");
        IReadOnlyList<AttendanceRecord> result =
        [
            .. records.Select(FromHr).OrderBy(record => record.Date).ThenBy(record => record.EmployeeNumber, StringComparer.Ordinal),
        ];

        LogAttendanceFetched(logger, result.Count);
        return result;
    }

    public async Task<IReadOnlyList<Employee>> FindEmployeesAsync(EmployeeLookup lookup, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(lookup);

        var employees = await GetAsync<List<HrEmployee?>>(
            Query(
                EmployeesPath,
                ("nik", lookup.EmployeeNumber),
                ("nama", lookup.EmployeeName),
                ("dept", lookup.Department),
                ("kota", lookup.City),
                ("pendidikan", lookup.EducationLevel)),
            cancellationToken);
        IReadOnlyList<Employee> result = [.. employees.Select(FromHr).OrderBy(employee => employee.EmployeeNumber, StringComparer.Ordinal)];

        LogEmployeesFetched(logger, result.Count);
        return result;
    }

    private async Task<T> GetAsync<T>(string pathAndQuery, CancellationToken cancellationToken)
    {
        HttpResponseMessage response;
        try
        {
            response = await httpClient.GetAsync(new Uri(pathAndQuery, UriKind.Relative), cancellationToken);
        }
        catch (HttpRequestException exception)
        {
            throw new AttendanceSourceException(
                AttendanceSourceError.Unavailable,
                $"The HR API is not reachable at {httpClient.BaseAddress}. Is it running, and is HrApi:BaseUrl right?",
                exception);
        }
        catch (TaskCanceledException exception) when (!cancellationToken.IsCancellationRequested)
        {
            // Cancelled, but not by the caller: HttpClient.Timeout expired.
            throw new AttendanceSourceException(
                AttendanceSourceError.Unavailable, $"The HR API did not answer within {httpClient.Timeout}.", exception);
        }

        using (response)
        {
            if (!response.IsSuccessStatusCode)
            {
                throw new AttendanceSourceException(
                    AttendanceSourceError.Failed, $"The HR API returned HTTP {(int)response.StatusCode}.");
            }

            try
            {
                return await response.Content.ReadFromJsonAsync<T>(cancellationToken)
                    ?? throw Unreadable("it is empty");
            }
            catch (JsonException exception)
            {
                throw new AttendanceSourceException(
                    AttendanceSourceError.Failed, "The HR API answered with something that is not valid JSON.", exception);
            }
        }
    }

    private static string ToQuery(AttendanceLookup lookup) =>
        Query(
            AttendancePath,
            ("nik", lookup.EmployeeNumber),
            ("nama", lookup.EmployeeName),
            ("dept", lookup.Department),
            ("from", lookup.From.ToString(DateFormat, CultureInfo.InvariantCulture)),
            ("to", lookup.To.ToString(DateFormat, CultureInfo.InvariantCulture)));

    /// <summary>The path with the given parameters, escaped; those without a value are left out.</summary>
    private static string Query(string path, params (string Name, string? Value)[] parameters)
    {
        var given = parameters.Where(parameter => parameter.Value is not null)
            .Select(parameter => $"{parameter.Name}={Uri.EscapeDataString(parameter.Value!)}")
            .ToList();
        return given.Count == 0 ? path : $"{path}?{string.Join('&', given)}";
    }

    private static Employee FromHr(HrEmployee? employee)
    {
        if (employee is not { Nik: { } nik, Nama: { } name, Dept: { } department })
        {
            throw new AttendanceSourceException(
                AttendanceSourceError.Failed, "The HR API answered with an employee that cannot be read: it misses nik, nama or dept.");
        }

        return new Employee(
            nik,
            name,
            department,
            employee.Lulusan,
            ParseEmployeeDate(employee.TglMasuk, "join date"),
            employee.Alamat,
            ParseEmployeeDate(employee.TglLahir, "birth date"),
            employee.Kota,
            employee.Pendidikan);
    }

    private static DateOnly? ParseEmployeeDate(string? date, string what) =>
        date is null ? null
        : DateOnly.TryParseExact(date, DateFormat, CultureInfo.InvariantCulture, DateTimeStyles.None, out var day) ? day
        : throw new AttendanceSourceException(
            AttendanceSourceError.Failed, $"The HR API answered with an employee that cannot be read: a {what} is not {DateFormat}.");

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

    [LoggerMessage(Level = LogLevel.Information, Message = "HR API returned {EmployeeCount} employees")]
    private static partial void LogEmployeesFetched(ILogger logger, int employeeCount);
}
