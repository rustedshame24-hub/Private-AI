namespace MockHrApi;

/// <summary>
/// Fictional HR data kept in memory: six employees in three departments over the working days of
/// 1-18 December 2026. Most days are ordinary (in 07:40-07:59, out 17:00-17:15); the exceptions below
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
        new("K-001", "Budi Santoso", "Produksi"),
        new("K-002", "Siti Aminah", "Produksi"),
        new("K-003", "Andi Wijaya", "Quality Control"),
        new("K-004", "Dewi Kartika", "Quality Control"),
        new("K-005", "Agus Setiawan", "Gudang"),
        new("K-006", "Rina Marlina", "Gudang"),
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
