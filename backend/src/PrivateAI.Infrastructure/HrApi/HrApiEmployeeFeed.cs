using System.Globalization;
using Microsoft.Extensions.Logging;
using PrivateAI.Application.Attendance;
using PrivateAI.Application.Employees;

namespace PrivateAI.Infrastructure.HrApi;

/// <summary>
/// <see cref="IEmployeeFeed"/> backed by the HR system's GET api/employees without filters: every employee at once,
/// which Private AI keeps for the day and filters itself. The HR field names and formats are known only here.
/// </summary>
/// <remarks>
/// A failure is logged here, without employee data, as the employee tools may answer from yesterday's copy instead
/// and the failure would otherwise go unseen.
/// </remarks>
internal sealed partial class HrApiEmployeeFeed(HttpClient httpClient, ILogger<HrApiEmployeeFeed> logger) : IEmployeeFeed
{
    private const string EmployeesPath = "api/employees";
    private const string DateFormat = "yyyy-MM-dd";

    public async Task<IReadOnlyList<Employee>> FetchAllAsync(CancellationToken cancellationToken)
    {
        try
        {
            var employees = await HrApiHttp.GetAsync<List<HrEmployee?>>(httpClient, EmployeesPath, cancellationToken);
            IReadOnlyList<Employee> result = [.. employees.Select(FromHr).OrderBy(employee => employee.EmployeeNumber, StringComparer.Ordinal)];
            LogEmployeesFetched(logger, result.Count);
            return result;
        }
        catch (AttendanceSourceException exception)
        {
            LogEmployeesFailed(logger, exception.Error, exception);
            throw;
        }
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
            ParseDate(employee.TglMasuk, "join date"),
            employee.Alamat,
            ParseDate(employee.TglLahir, "birth date"),
            employee.Kota,
            employee.Pendidikan);
    }

    private static DateOnly? ParseDate(string? date, string what) =>
        date is null ? null
        : DateOnly.TryParseExact(date, DateFormat, CultureInfo.InvariantCulture, DateTimeStyles.None, out var day) ? day
        : throw new AttendanceSourceException(
            AttendanceSourceError.Failed, $"The HR API answered with an employee that cannot be read: a {what} is not {DateFormat}.");

    [LoggerMessage(Level = LogLevel.Information, Message = "HR API returned {EmployeeCount} employees")]
    private static partial void LogEmployeesFetched(ILogger logger, int employeeCount);

    [LoggerMessage(Level = LogLevel.Warning, Message = "HR API employees could not be fetched ({Error})")]
    private static partial void LogEmployeesFailed(ILogger logger, AttendanceSourceError error, Exception exception);
}
