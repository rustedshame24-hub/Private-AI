using PrivateAI.Application.Attendance;

namespace PrivateAI.UnitTests.Application.Attendance;

/// <summary>HR system in memory: remembers every lookup and answers from a fixed list (fictional people).</summary>
internal sealed class FakeAttendanceSource : IAttendanceSource
{
    public List<AttendanceLookup> Lookups { get; } = [];

    public List<AttendanceRecord> Records { get; } = [];

    public List<EmployeeLookup> EmployeeLookups { get; } = [];

    public List<Employee> Employees { get; } = [];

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

    /// <summary>Matched like attendance: number, department, city and education level exactly, part of the name ignoring case.</summary>
    public Task<IReadOnlyList<Employee>> FindEmployeesAsync(EmployeeLookup lookup, CancellationToken cancellationToken)
    {
        EmployeeLookups.Add(lookup);
        if (Failure is not null)
        {
            return Task.FromException<IReadOnlyList<Employee>>(Failure);
        }

        IReadOnlyList<Employee> found =
        [
            .. Employees.Where(employee =>
                (lookup.EmployeeNumber is null || employee.EmployeeNumber == lookup.EmployeeNumber)
                && (lookup.EmployeeName is null || employee.Name.Contains(lookup.EmployeeName, StringComparison.OrdinalIgnoreCase))
                && (lookup.Department is null || employee.Department == lookup.Department)
                && (lookup.City is null || employee.City == lookup.City)
                && (lookup.EducationLevel is null || employee.EducationLevel == lookup.EducationLevel)),
        ];
        return Task.FromResult(found);
    }
}

/// <summary>Fictional employees, as in the dummy HR system.</summary>
internal static class Employees
{
    public static readonly Employee Budi = new(
        "K-001", "Budi Santoso", "Produksi", "S1 Teknik Industri, Universitas Diponegoro", new DateOnly(2018, 3, 5), "Jl. Kenanga No. 14, Bekasi",
        new DateOnly(1988, 12, 19), "Bekasi", "S1");

    public static readonly Employee Siti = new(
        "K-002", "Siti Aminah", "Produksi", "D3 Teknik Kimia, Politeknik Negeri Bandung", new DateOnly(2020, 7, 13), "Jl. Melati Raya No. 8, Cikarang",
        new DateOnly(1995, 7, 3), "Cikarang", "D3");

    public static readonly Employee Agus = new(
        "K-005", "Agus Setiawan", "Gudang", "SMK Teknik Mesin, SMKN 1 Cikarang", new DateOnly(2015, 5, 18), "Jl. Flamboyan Gg. 3 No. 2, Cikarang",
        new DateOnly(1972, 9, 30), "Cikarang", "SMK");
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
