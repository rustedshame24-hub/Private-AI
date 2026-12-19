using PrivateAI.Application.Attendance;

namespace PrivateAI.UnitTests.Application.Attendance;

/// <summary>HR system in memory: remembers every lookup and answers from a fixed list (fictional people).</summary>
internal sealed class FakeAttendanceSource : IAttendanceSource
{
    public List<AttendanceLookup> Lookups { get; } = [];

    public List<AttendanceRecord> Records { get; } = [];

    public Exception? Failure { get; set; }

    public Task<IReadOnlyList<AttendanceRecord>> FindAsync(AttendanceLookup lookup, CancellationToken cancellationToken)
    {
        Lookups.Add(lookup);
        if (Failure is not null)
        {
            return Task.FromException<IReadOnlyList<AttendanceRecord>>(Failure);
        }

        IReadOnlyList<AttendanceRecord> found =
        [
            .. Records.Where(record =>
                (lookup.EmployeeNumber is null || record.EmployeeNumber == lookup.EmployeeNumber)
                && (lookup.EmployeeName is null || record.EmployeeName.Contains(lookup.EmployeeName, StringComparison.OrdinalIgnoreCase))
                && (lookup.Department is null || record.Department == lookup.Department)
                && record.Date >= lookup.From
                && record.Date <= lookup.To),
        ];
        return Task.FromResult(found);
    }
}

internal static class People
{
    public static AttendanceRecord Budi(int day, string? clockIn = "07:45", string? clockOut = "17:05") =>
        Present("K-001", "Budi Santoso", "Produksi", day, clockIn, clockOut);

    public static AttendanceRecord Agus(int day, string? clockIn = "07:50", string? clockOut = "17:00") =>
        Present("K-005", "Agus Setiawan", "Gudang", day, clockIn, clockOut);

    public static AttendanceRecord Siti(int day, AttendanceStatus status) =>
        new("K-002", "Siti Aminah", "Produksi", December(day), null, null, status);

    public static DateOnly December(int day) => new(2026, 12, day);

    private static AttendanceRecord Present(string nik, string name, string department, int day, string? clockIn, string? clockOut) =>
        new(nik, name, department, December(day), Time(clockIn), Time(clockOut), AttendanceStatus.Present);

    private static TimeOnly? Time(string? value) =>
        value is null ? null : TimeOnly.Parse(value, System.Globalization.CultureInfo.InvariantCulture);
}
