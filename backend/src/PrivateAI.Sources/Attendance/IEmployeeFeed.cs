namespace PrivateAI.Sources.Attendance;

/// <summary>
/// The HR system's employees, for the questions about attendance that ask about the people as well: every employee at
/// once, at most once a day (implemented in Infrastructure by an HTTP client for the HR API, today the dummy in
/// simulators/HrSimulator/src/HrSimulator).
/// </summary>
public interface IEmployeeFeed
{
    /// <summary>Every employee in the HR system.</summary>
    /// <exception cref="AttendanceSourceException">The HR system is unreachable or answered something unusable.</exception>
    Task<IReadOnlyList<Employee>> FetchAllAsync(CancellationToken cancellationToken);
}
