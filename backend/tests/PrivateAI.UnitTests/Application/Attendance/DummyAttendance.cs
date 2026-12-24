using PrivateAI.Application.Attendance;

namespace PrivateAI.UnitTests.Application.Attendance;

/// <summary>
/// The dummy HR system's attendance (simulators/HrSimulator/src/HrSimulator/DummyHrData.cs), built the same way: six fictional employees over
/// the working days of 1-18 December 2026 (84 days), with the same exceptions. The scenarios of
/// docs/arsitektur/03-hasil-ukur.md ("Query absensi") are written against these numbers.
/// </summary>
internal static class DummyAttendance
{
    private static readonly DateOnly FirstDay = new(2026, 12, 1);
    private static readonly DateOnly LastDay = new(2026, 12, 18);
    private static readonly TimeOnly EarliestIn = new(7, 40);
    private static readonly TimeOnly EarliestOut = new(17, 0);

    private static readonly Dictionary<(string Nik, int Day), (AttendanceStatus Status, TimeOnly? In, TimeOnly? Out)> Exceptions = new()
    {
        [("K-001", 2)] = (AttendanceStatus.Present, new TimeOnly(8, 25), new TimeOnly(17, 20)),
        [("K-001", 9)] = (AttendanceStatus.Present, new TimeOnly(8, 12), new TimeOnly(17, 5)),
        [("K-002", 3)] = (AttendanceStatus.Sick, null, null),
        [("K-002", 4)] = (AttendanceStatus.Sick, null, null),
        [("K-003", 15)] = (AttendanceStatus.Present, new TimeOnly(8, 40), new TimeOnly(17, 30)),
        [("K-004", 10)] = (AttendanceStatus.Leave, null, null),
        [("K-004", 11)] = (AttendanceStatus.Leave, null, null),
        [("K-005", 7)] = (AttendanceStatus.Present, new TimeOnly(7, 55), null),
        [("K-006", 18)] = (AttendanceStatus.Leave, null, null),
    };

    /// <summary>Every day of every employee, by date then employee number.</summary>
    public static IReadOnlyList<AttendanceRecord> Records { get; } = Build();

    /// <summary>Every day, joined with the employee's details as the attendance service joins them.</summary>
    public static IReadOnlyList<AttendanceRow> Rows { get; } =
        [.. Records.Select(record => new AttendanceRow(record, Employees.All.Single(employee => employee.EmployeeNumber == record.EmployeeNumber)))];

    /// <summary>December as the HR system's summary counts it: days per department and status.</summary>
    public static IReadOnlyList<AttendanceSummaryRow> Summary { get; } =
    [
        .. Records
            .GroupBy(record => (record.Department, record.Status))
            .OrderBy(group => group.Key.Department, StringComparer.Ordinal)
            .ThenBy(group => group.Key.Status)
            .Select(group => new AttendanceSummaryRow(FirstDay, group.Key.Department, group.Key.Status, group.Count())),
    ];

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

            for (var index = 0; index < Employees.All.Count; index++)
            {
                var employee = Employees.All[index];
                var (status, clockIn, clockOut) = Exceptions.TryGetValue((employee.EmployeeNumber, day.Day), out var exception)
                    ? exception
                    : (AttendanceStatus.Present,
                        EarliestIn.AddMinutes(((index * 7) + (dayIndex * 3)) % 20),
                        EarliestOut.AddMinutes(((index * 5) + (dayIndex * 4)) % 16));
                records.Add(new AttendanceRecord(employee.EmployeeNumber, employee.Name, employee.Department, day, clockIn, clockOut, status));
            }

            dayIndex++;
        }

        return records;
    }
}
