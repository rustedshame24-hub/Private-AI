using PrivateAI.Application.Attendance;
using PrivateAI.Application.Employees;
using PrivateAI.Application.Snapshots;
using PrivateAI.Infrastructure.Snapshots;

namespace PrivateAI.UnitTests.Application.Attendance;

/// <summary>HR system's attendance in memory: remembers every lookup and answers from a fixed list (fictional people).</summary>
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

/// <summary>The HR system's employees in memory: counts the fetches and can be told to fail (fictional people).</summary>
internal sealed class FakeEmployeeFeed : IEmployeeFeed
{
    public List<Employee> Employees { get; } = [];

    public int Fetches { get; private set; }

    public Exception? Failure { get; set; }

    public Task<IReadOnlyList<Employee>> FetchAllAsync(CancellationToken cancellationToken)
    {
        Fetches++;
        return Failure is not null
            ? Task.FromException<IReadOnlyList<Employee>>(Failure)
            : Task.FromResult<IReadOnlyList<Employee>>([.. Employees]);
    }
}

/// <summary>The employee tools over a fake HR system, with the real daily cache and query engine.</summary>
internal static class EmployeeTools
{
    public static EmployeeToolbox Create(FakeEmployeeFeed feed, TimeProvider clock, AttendanceOptions? options = null) =>
        new(new EmployeeService(feed, new SnapshotCache(new InMemorySnapshotStore(), new SnapshotOptions(), clock), clock), options ?? new AttendanceOptions());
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

    public static readonly Employee Andi = new(
        "K-003", "Andi Wijaya", "Quality Control", "S1 Kimia, Institut Teknologi Bandung", new DateOnly(2016, 1, 11), "Perum Griya Asri Blok C2 No. 5, Bekasi",
        new DateOnly(1979, 1, 25), "Bekasi", "S1");

    public static readonly Employee Dewi = new(
        "K-004", "Dewi Kartika", "Quality Control", "S1 Teknologi Pangan, Institut Pertanian Bogor", new DateOnly(2021, 9, 1), "Jl. Anggrek No. 21, Karawang",
        new DateOnly(1996, 12, 18), "Karawang", "S1");

    public static readonly Employee Agus = new(
        "K-005", "Agus Setiawan", "Gudang", "SMK Teknik Mesin, SMKN 1 Cikarang", new DateOnly(2015, 5, 18), "Jl. Flamboyan Gg. 3 No. 2, Cikarang",
        new DateOnly(1972, 9, 30), "Cikarang", "SMK");

    public static readonly Employee Rina = new(
        "K-006", "Rina Marlina", "Gudang", "D3 Manajemen Logistik, Universitas Gadjah Mada", new DateOnly(2022, 2, 14), "Jl. Cempaka No. 30, Bekasi",
        new DateOnly(1998, 12, 27), "Bekasi", "D3");

    /// <summary>All six, as the dummy HR system lists them.</summary>
    public static IReadOnlyList<Employee> All => [Budi, Siti, Andi, Dewi, Agus, Rina];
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
