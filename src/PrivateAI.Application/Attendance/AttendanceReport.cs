using System.Globalization;
using System.Text;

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

    public static string List(IReadOnlyList<AttendanceRecord> records, AttendanceLookup lookup, AttendanceOptions options)
    {
        if (records.Count == 0)
        {
            return NothingFound(lookup);
        }

        var shown = records.Take(options.MaxRecordsForModel).ToList();
        var text = new StringBuilder()
            .AppendLine(CultureInfo.InvariantCulture, $"{records.Count} attendance records {Describe(lookup)}:");
        foreach (var record in shown)
        {
            text.AppendLine(CultureInfo.InvariantCulture,
                $"- {Day(record.Date)}: {Who(record)} {Status(record, options)}; {Times(record)}.");
        }

        if (shown.Count < records.Count)
        {
            text.AppendLine(CultureInfo.InvariantCulture,
                $"Only the first {shown.Count} of {records.Count} records are shown. Ask the user to narrow the employee or the dates.");
        }

        return text.Append(Legend(options)).ToString();
    }

    public static string Summary(IReadOnlyList<AttendanceRecord> records, AttendanceLookup lookup, AttendanceOptions options)
    {
        if (records.Count == 0)
        {
            return NothingFound(lookup);
        }

        var text = new StringBuilder()
            .AppendLine(CultureInfo.InvariantCulture, $"Attendance summary {Describe(lookup)}, one line per employee:");
        foreach (var days in records.GroupBy(record => record.EmployeeNumber).OrderBy(group => group.Key, StringComparer.Ordinal))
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

        return text.Append(Legend(options)).ToString();
    }

    public static string NothingFound(AttendanceLookup lookup) =>
        $"No attendance records {Describe(lookup)}. Tell the user that no attendance data was found; do not guess.";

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
