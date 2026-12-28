using PrivateAI.SharedKernel.Chat;
using PrivateAI.Sources.Connectors.Rest;

namespace PrivateAI.UnitTests.Application.Attendance;

/// <summary>What the fake HR system says about one day of one employee.</summary>
internal enum AttendanceStatus
{
    Present,
    Sick,
    Leave,
}

/// <summary>One day of one employee; <c>null</c> times were not recorded.</summary>
internal sealed record AttendanceRecord(
    string EmployeeNumber, string EmployeeName, string Department, DateOnly Date, TimeOnly? ClockIn, TimeOnly? ClockOut, AttendanceStatus Status);

/// <summary>How many days one department had with one status in one month.</summary>
/// <param name="Month">Its first day.</param>
internal sealed record AttendanceSummaryRow(DateOnly Month, string Department, AttendanceStatus Status, int Days);

/// <summary>One employee.</summary>
internal sealed record Employee(
    string EmployeeNumber, string Name, string Department, string? Education, DateOnly? JoinDate, string? Address, DateOnly? BirthDate, string? City, string? EducationLevel);

/// <summary>
/// The HR system's attendance as whole periods, in memory: answers from fixed lists, remembers every period asked for,
/// and can be told to fail (fictional people).
/// </summary>
internal sealed class FakeAttendanceFeed
{
    private readonly Lock _gate = new();

    public List<AttendanceRecord> Records { get; } = [];

    public List<AttendanceSummaryRow> Summary { get; } = [];

    /// <summary>The periods asked for with <see cref="FetchAsync"/>, in the order asked.</summary>
    public List<(DateOnly First, DateOnly Last)> Fetches { get; } = [];

    /// <summary>The periods asked for with <see cref="FetchSummaryAsync"/>, in the order asked.</summary>
    public List<(DateOnly First, DateOnly Last)> SummaryFetches { get; } = [];

    public Exception? Failure { get; set; }

    public Task<IReadOnlyList<AttendanceRecord>> FetchAsync(DateOnly first, DateOnly last, CancellationToken cancellationToken)
    {
        lock (_gate)
        {
            Fetches.Add((first, last));
        }

        return Failure is not null
            ? Task.FromException<IReadOnlyList<AttendanceRecord>>(Failure)
            : Task.FromResult<IReadOnlyList<AttendanceRecord>>([.. Records.Where(record => record.Date >= first && record.Date <= last)]);
    }

    public Task<IReadOnlyList<AttendanceSummaryRow>> FetchSummaryAsync(DateOnly first, DateOnly last, CancellationToken cancellationToken)
    {
        lock (_gate)
        {
            SummaryFetches.Add((first, last));
        }

        return Failure is not null
            ? Task.FromException<IReadOnlyList<AttendanceSummaryRow>>(Failure)
            : Task.FromResult<IReadOnlyList<AttendanceSummaryRow>>([.. Summary.Where(row => row.Month >= first && row.Month <= last)]);
    }
}

/// <summary>The HR system's employees in memory: counts the fetches and can be told to fail (fictional people).</summary>
internal sealed class FakeEmployeeFeed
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

/// <summary>The attendance tools of the file over a fake HR system, with the real daily cache and query engine.</summary>
internal static class AttendanceTools
{
    public const string DataTool = "data_absensi";
    public const string CountTool = "jumlah_absensi";
    public const string HelpTool = "bantuan_absensi";

    /// <summary>What the model is told when a pie was asked per employee: 14 days present each would say nothing.</summary>
    public const string SplitByStatusNote = "A pie chart of all days can only be split by status or by department, so the split by status was drawn.";

    /// <param name="definition">The file with something else in it, such as other limits; <c>null</c> for the file as it is.</param>
    public static RestToolbox Create(
        FakeAttendanceFeed feed, FakeEmployeeFeed employees, TimeProvider clock, RestConnectorDefinition? definition = null, RecordingConnectorCallLog? calls = null) =>
        new(definition ?? AttendanceFile.Definition, AttendanceFile.Connection(feed, employees, clock, definition, calls), [AttendanceFile.Id, new SourceId("employees")], clock);

    /// <summary>The tools over an HR system without any attendance or employees.</summary>
    public static RestToolbox Empty(TimeProvider? clock = null) =>
        Create(new FakeAttendanceFeed(), new FakeEmployeeFeed(), clock ?? TimeProvider.System);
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
