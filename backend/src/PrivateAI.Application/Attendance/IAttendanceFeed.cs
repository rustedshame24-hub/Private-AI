namespace PrivateAI.Application.Attendance;

/// <summary>
/// The HR system's attendance as Private AI keeps it for the day: every employee's days of a period at once, or the HR
/// system's own counts for long periods. Private AI filters and counts itself, so nothing about an employee is sent.
/// Implemented in Infrastructure by an HTTP client for the HR API (today the dummy in simulators/HrSimulator/src/HrSimulator).
/// </summary>
public interface IAttendanceFeed
{
    /// <summary>Every employee's days from <paramref name="first"/> to <paramref name="last"/>, by date then employee number.</summary>
    /// <exception cref="AttendanceSourceException">The HR system is unreachable or answered something unusable.</exception>
    Task<IReadOnlyList<AttendanceRecord>> FetchAsync(DateOnly first, DateOnly last, CancellationToken cancellationToken);

    /// <summary>Days per month, department and status from <paramref name="first"/> to <paramref name="last"/>, as the HR system counts them.</summary>
    /// <exception cref="AttendanceSourceException">The HR system is unreachable or answered something unusable.</exception>
    Task<IReadOnlyList<AttendanceSummaryRow>> FetchSummaryAsync(DateOnly first, DateOnly last, CancellationToken cancellationToken);
}

/// <summary>The days of one status in one department in one month, as the HR system counts them.</summary>
/// <param name="Month">The month, as its first day.</param>
public sealed record AttendanceSummaryRow(DateOnly Month, string Department, AttendanceStatus Status, int Days);
