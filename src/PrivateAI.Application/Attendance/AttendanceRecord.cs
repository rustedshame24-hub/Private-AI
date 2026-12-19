namespace PrivateAI.Application.Attendance;

/// <summary>What an employee's day was in the HR system: Hadir, Sakit or Cuti.</summary>
public enum AttendanceStatus
{
    /// <summary>At work (Hadir).</summary>
    Present,

    /// <summary>Off sick (Sakit). Health information: personal data that needs extra care.</summary>
    Sick,

    /// <summary>On leave (Cuti).</summary>
    Leave,
}

/// <summary>
/// One employee's day as the HR system reports it. Private AI does not store these: they are fetched when
/// the user asks and only passed to the model.
/// </summary>
/// <param name="EmployeeNumber">The company's employee number (NIK karyawan), not the national ID number.</param>
/// <param name="ClockIn">When the employee clocked in; null on sick and leave days.</param>
/// <param name="ClockOut">When the employee clocked out; null when not recorded.</param>
public sealed record AttendanceRecord(
    string EmployeeNumber,
    string EmployeeName,
    string Department,
    DateOnly Date,
    TimeOnly? ClockIn,
    TimeOnly? ClockOut,
    AttendanceStatus Status);

/// <summary>Which attendance to fetch. At most one of employee number and name; dates are inclusive.</summary>
/// <param name="EmployeeName">Part of the employee's name.</param>
public sealed record AttendanceLookup(
    string? EmployeeNumber,
    string? EmployeeName,
    string? Department,
    DateOnly From,
    DateOnly To);

/// <summary>
/// An employee as the HR system knows them. <see cref="EmployeeNumber"/> (NIK) links them to their attendance.
/// Every detail after the department may be missing in the HR system.
/// </summary>
/// <param name="Education">Where they studied (lulusan), for example "S1 Kimia, Institut Teknologi Bandung".</param>
/// <param name="EducationLevel">The level of education (pendidikan), for example "S1", "D3" or "SMK".</param>
/// <param name="City">The city they live in (kota).</param>
public sealed record Employee(
    string EmployeeNumber,
    string Name,
    string Department,
    string? Education,
    DateOnly? JoinDate,
    string? Address,
    DateOnly? BirthDate = null,
    string? City = null,
    string? EducationLevel = null);

/// <summary>
/// Which employees to fetch from the HR system; every filter is optional. <paramref name="EmployeeName"/> may be part
/// of a name; the others match whole values.
/// </summary>
public sealed record EmployeeLookup(
    string? EmployeeNumber, string? EmployeeName, string? Department, string? City = null, string? EducationLevel = null);

/// <summary>
/// The HR system: attendance and the employees it belongs to, linked by employee number. Implemented in
/// Infrastructure by an HTTP client for the HR API (today the dummy in mocks/MockHrApi).
/// </summary>
public interface IAttendanceSource
{
    /// <summary>Attendance matching the lookup, ordered by date then employee number.</summary>
    /// <exception cref="AttendanceSourceException">The HR system is unreachable or answered something unusable.</exception>
    Task<IReadOnlyList<AttendanceRecord>> FindAsync(AttendanceLookup lookup, CancellationToken cancellationToken);

    /// <summary>Employees matching the lookup, ordered by employee number.</summary>
    /// <exception cref="AttendanceSourceException">The HR system is unreachable or answered something unusable.</exception>
    Task<IReadOnlyList<Employee>> FindEmployeesAsync(EmployeeLookup lookup, CancellationToken cancellationToken);
}

public enum AttendanceSourceError
{
    /// <summary>The HR system did not answer (down, wrong address, timeout).</summary>
    Unavailable,

    /// <summary>The HR system answered with an error or data that cannot be read.</summary>
    Failed,
}

/// <summary>The HR system could not provide attendance. The message is safe to show and says what to check.</summary>
public sealed class AttendanceSourceException : Exception
{
    public AttendanceSourceException()
    {
    }

    public AttendanceSourceException(string message)
        : base(message)
    {
    }

    public AttendanceSourceException(string message, Exception innerException)
        : base(message, innerException)
    {
    }

    public AttendanceSourceException(AttendanceSourceError error, string message, Exception? innerException = null)
        : base(message, innerException)
    {
        Error = error;
    }

    public AttendanceSourceError Error { get; } = AttendanceSourceError.Failed;
}
