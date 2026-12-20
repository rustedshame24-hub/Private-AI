using System.Globalization;
using System.Text;
using PrivateAI.Application.Chat;

namespace PrivateAI.Application.Attendance;

/// <summary>
/// Writes HR data for the model. Small models are poor at comparing times and counting, so the code does
/// that: late days and missing clock-outs are marked on each line, and the summary has the totals.
/// One sentence per record: llama3.1:8b read these more reliably than a table with "|" columns (measured).
/// </summary>
internal static class AttendanceReport
{
    private const string Late = "terlambat";
    private const string NoClockOut = "tanpa absen pulang";

    /// <summary>
    /// The records day by day, or only the days of <paramref name="status"/>. The code picks those days: measured with
    /// qwen3:8b, "siapa yang tidak hadir bagian gudang bulan desember" got all 28 days of the department, and the one
    /// Cuti line among 27 Hadir lines was missed, so the answer said everyone was present (1 of 1).
    /// </summary>
    public static ChatToolResult List(
        IReadOnlyList<AttendanceRecord> records, AttendanceLookup lookup, StatusFilter? status, AttendanceOptions options)
    {
        IReadOnlyList<AttendanceRecord> listed = status is { } filter ? [.. records.Where(record => filter.Includes(record.Status))] : records;
        if (listed.Count == 0)
        {
            return Found(records.Count == 0 ? NothingFound(lookup) : NoneWithStatus(records.Count, lookup, status!.Value), 0);
        }

        var shown = listed.Take(options.MaxRecordsForModel).ToList();
        var text = new StringBuilder()
            .AppendLine(CultureInfo.InvariantCulture, $"{listed.Count} attendance records{WithStatus(status)} {Describe(lookup)}:");
        foreach (var record in shown)
        {
            text.AppendLine(CultureInfo.InvariantCulture,
                $"- {Day(record.Date)}: {Who(record)} {Status(record, options)}; {Times(record)}.");
        }

        if (shown.Count < listed.Count)
        {
            text.AppendLine(CultureInfo.InvariantCulture,
                $"Only the first {shown.Count} of {listed.Count} records are shown. Ask the user to narrow the employee or the dates.");
        }

        return Found(text.Append(Legend(options)).ToString(), listed.Count);
    }

    /// <summary>
    /// Counts per employee, or only for the employees with a day of <paramref name="status"/>. Those keep every count,
    /// not only the days asked about: "hadir 0" beside "sakit 2" would read as never present.
    /// </summary>
    public static ChatToolResult Summary(
        IReadOnlyList<AttendanceRecord> records, AttendanceLookup lookup, StatusFilter? status, AttendanceOptions options)
    {
        var employees = records.GroupBy(record => record.EmployeeNumber, StringComparer.Ordinal)
            .Where(days => status is not { } filter || days.Any(day => filter.Includes(day.Status)))
            .OrderBy(group => group.Key, StringComparer.Ordinal)
            .ToList();
        if (employees.Count == 0)
        {
            return Found(records.Count == 0 ? NothingFound(lookup) : NoneWithStatus(records.Count, lookup, status!.Value), 0);
        }

        var whose = status is { } asked
            ? $" of the employees with at least one day of status {asked.Describe()}, one line per employee with all their days:"
            : ", one line per employee:";
        var text = new StringBuilder()
            .AppendLine(CultureInfo.InvariantCulture, $"Attendance summary {Describe(lookup)}{whose}");
        foreach (var days in employees)
        {
            var present = days.Where(day => day.Status == AttendanceStatus.Present).ToList();
            text.AppendLine(CultureInfo.InvariantCulture,
                $"- {Who(days.First())}: {days.Count()} hari tercatat; " +
                $"hadir {present.Count}; " +
                $"{Late} {Counted(present.Where(day => IsLate(day, options)), day => $"{Day(day.Date)} {Time(day.ClockIn!.Value)}")}; " +
                $"{NoClockOut} {Counted(present.Where(day => day.ClockOut is null), day => Day(day.Date))}; " +
                $"sakit {Counted(days.Where(day => day.Status == AttendanceStatus.Sick), day => Day(day.Date))}; " +
                $"cuti {Counted(days.Where(day => day.Status == AttendanceStatus.Leave), day => Day(day.Date))}.");
        }

        return Found(text.Append(Legend(options)).ToString(), employees.Sum(days => days.Count()));
    }

    public static string NothingFound(AttendanceLookup lookup) =>
        $"No attendance records {Describe(lookup)}. Tell the user that no attendance data was found; do not guess.";

    /// <summary>Records were found, but none of the status asked about: that is the answer, not missing data.</summary>
    private static string NoneWithStatus(int found, AttendanceLookup lookup, StatusFilter status) =>
        string.Create(CultureInfo.InvariantCulture,
            $"None of the {found} attendance records {Describe(lookup)} has status {status.Describe()}. Tell the user that no day in this period had that status; do not guess.");

    private static string WithStatus(StatusFilter? status) => status is { } filter ? $" with status {filter.Describe()}" : string.Empty;

    private static ChatToolResult Found(string content, int recordCount) => new(content, Succeeded: true, recordCount);

    /// <summary>"for employee number "K-001" in department "Gudang" from 2026-12-01 to 2026-12-18".</summary>
    public static string Describe(AttendanceLookup lookup)
    {
        var who = (lookup.EmployeeNumber, lookup.EmployeeName) switch
        {
            ({ } number, _) => $" for employee number \"{number}\"",
            (_, { } name) => $" for employees named like \"{name}\"",
            _ => string.Empty,
        };
        var where = lookup.Department is { } department ? $" in department \"{department}\"" : string.Empty;
        return $"{who}{where} from {Day(lookup.From)} to {Day(lookup.To)}".TrimStart();
    }

    private static string Who(AttendanceRecord record) => $"{record.EmployeeName} ({record.EmployeeNumber}, {record.Department})";

    /// <summary>"masuk 07:55, pulang 17:09", "masuk 07:55, jam pulang tidak tercatat" or "tanpa jam masuk".</summary>
    private static string Times(AttendanceRecord record) => (record.ClockIn, record.ClockOut) switch
    {
        ({ } clockIn, { } clockOut) => $"masuk {Time(clockIn)}, pulang {Time(clockOut)}",
        ({ } clockIn, null) => $"masuk {Time(clockIn)}, jam pulang tidak tercatat",
        (null, { } clockOut) => $"tanpa jam masuk, pulang {Time(clockOut)}",
        (null, null) => "tanpa jam masuk",
    };

    private static string Status(AttendanceRecord record, AttendanceOptions options) => record.Status switch
    {
        AttendanceStatus.Present when IsLate(record, options) => $"Hadir, {Late}",
        AttendanceStatus.Present when record.ClockOut is null => $"Hadir, {NoClockOut}",
        AttendanceStatus.Present => "Hadir",
        AttendanceStatus.Sick => "Sakit",
        AttendanceStatus.Leave => "Cuti",
        _ => throw new ArgumentOutOfRangeException(nameof(record), record.Status, "Unknown attendance status."),
    };

    private static bool IsLate(AttendanceRecord record, AttendanceOptions options) =>
        record.ClockIn is { } clockIn && clockIn > options.LateAfter;

    /// <summary>"2 (2026-12-02, 2026-12-09)", or "0" when there are none.</summary>
    private static string Counted(IEnumerable<AttendanceRecord> days, Func<AttendanceRecord, string> describe)
    {
        var listed = days.Select(describe).ToList();
        return listed.Count == 0
            ? "0"
            : string.Create(CultureInfo.InvariantCulture, $"{listed.Count} ({string.Join(", ", listed)})");
    }

    private static string Legend(AttendanceOptions options) =>
        $"Late (terlambat) means clocking in after {Time(options.LateAfter)}.";

    public static string Day(DateOnly date) => date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);

    private static string Time(TimeOnly time) => time.ToString("HH:mm", CultureInfo.InvariantCulture);
}
