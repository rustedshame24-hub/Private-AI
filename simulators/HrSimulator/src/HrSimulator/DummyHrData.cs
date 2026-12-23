namespace HrSimulator;

/// <summary>
/// Fictional HR data kept in memory: six employees in three departments (with their education, city, birth date,
/// join date and address, all made up) over the working days of 1-18 December 2026. Three birthdays fall in December
/// (Dewi on the 18th, Budi on the 19th, Rina on the 27th), so "who has a birthday today?" has an answer, and Agus is
/// the one employee over 50. Most days are ordinary (in 07:40-07:59, out 17:00-17:15); the exceptions below
/// give the AI something to find. Any resemblance to real people is accidental.
/// </summary>
internal static class DummyHrData
{
    private static readonly DateOnly FirstDay = new(2026, 12, 1);
    private static readonly DateOnly LastDay = new(2026, 12, 18);
    private static readonly TimeOnly EarliestIn = new(7, 40);
    private static readonly TimeOnly EarliestOut = new(17, 0);
    private const int InSpreadMinutes = 20;
    private const int OutSpreadMinutes = 16;

    public static IReadOnlyList<Employee> Employees { get; } =
    [
        new("K-001", "Budi Santoso", "Produksi", "S1", "S1 Teknik Industri, Universitas Diponegoro", "Bekasi", new(1988, 12, 19), new(2018, 3, 5), "Jl. Kenanga No. 14, Bekasi"),
        new("K-002", "Siti Aminah", "Produksi", "D3", "D3 Teknik Kimia, Politeknik Negeri Bandung", "Cikarang", new(1995, 7, 3), new(2020, 7, 13), "Jl. Melati Raya No. 8, Cikarang"),
        new("K-003", "Andi Wijaya", "Quality Control", "S1", "S1 Kimia, Institut Teknologi Bandung", "Bekasi", new(1979, 1, 25), new(2016, 1, 11), "Perum Griya Asri Blok C2 No. 5, Bekasi"),
        new("K-004", "Dewi Kartika", "Quality Control", "S1", "S1 Teknologi Pangan, Institut Pertanian Bogor", "Karawang", new(1996, 12, 18), new(2021, 9, 1), "Jl. Anggrek No. 21, Karawang"),
        new("K-005", "Agus Setiawan", "Gudang", "SMK", "SMK Teknik Mesin, SMKN 1 Cikarang", "Cikarang", new(1972, 9, 30), new(2015, 5, 18), "Jl. Flamboyan Gg. 3 No. 2, Cikarang"),
        new("K-006", "Rina Marlina", "Gudang", "D3", "D3 Manajemen Logistik, Universitas Gadjah Mada", "Bekasi", new(1998, 12, 27), new(2022, 2, 14), "Jl. Cempaka No. 30, Bekasi"),
    ];

    /// <summary>Days that are not ordinary, by employee number and day of December.</summary>
    private static readonly Dictionary<(string Nik, int Day), (string Status, TimeOnly? In, TimeOnly? Out)> Exceptions = new()
    {
        [("K-001", 2)] = (AttendanceRecord.Present, new TimeOnly(8, 25), new TimeOnly(17, 20)),
        [("K-001", 9)] = (AttendanceRecord.Present, new TimeOnly(8, 12), new TimeOnly(17, 5)),
        [("K-002", 3)] = (AttendanceRecord.Sick, null, null),
        [("K-002", 4)] = (AttendanceRecord.Sick, null, null),
        [("K-003", 15)] = (AttendanceRecord.Present, new TimeOnly(8, 40), new TimeOnly(17, 30)),
        [("K-004", 10)] = (AttendanceRecord.Leave, null, null),
        [("K-004", 11)] = (AttendanceRecord.Leave, null, null),
        [("K-005", 7)] = (AttendanceRecord.Present, new TimeOnly(7, 55), null), // forgot to clock out
        [("K-006", 18)] = (AttendanceRecord.Leave, null, null),
    };

    public static IReadOnlyList<AttendanceRecord> Attendance { get; } = Build();

    private static List<AttendanceRecord> Build()
    {
        var records = new List<AttendanceRecord>();
        var dayIndex = 0;
        for (var day = FirstDay; day <= LastDay; day = day.AddDays(1))
        {
            if (day.DayOfWeek is DayOfWeek.Saturday or DayOfWeek.Sunday)
            {
                continue;
            }

            for (var employeeIndex = 0; employeeIndex < Employees.Count; employeeIndex++)
            {
                var employee = Employees[employeeIndex];
                records.Add(Exceptions.TryGetValue((employee.Nik, day.Day), out var exception)
                    ? new AttendanceRecord(employee, day, exception.In, exception.Out, exception.Status)
                    : Ordinary(employee, day, employeeIndex, dayIndex));
            }

            dayIndex++;
        }

        return records;
    }

    // Varies the minutes a little per person and day, always the same for the same inputs.
    private static AttendanceRecord Ordinary(Employee employee, DateOnly day, int employeeIndex, int dayIndex) => new(
        employee,
        day,
        EarliestIn.AddMinutes(((employeeIndex * 7) + (dayIndex * 3)) % InSpreadMinutes),
        EarliestOut.AddMinutes(((employeeIndex * 5) + (dayIndex * 4)) % OutSpreadMinutes),
        AttendanceRecord.Present);
}
