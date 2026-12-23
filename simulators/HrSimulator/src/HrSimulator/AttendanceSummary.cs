using System.Globalization;

namespace HrSimulator;

/// <summary>
/// GET /api/attendance/summary: days per month, department and status over a period, counted by the HR system, so a
/// question over a year asks for a few dozen rows instead of every employee's every day. Both dates are required.
/// </summary>
internal static class AttendanceSummary
{
    private const string MonthFormat = "yyyy-MM";
    private const string DateFormat = "yyyy-MM-dd";

    /// <summary>The period, read like GET /api/attendance reads it; the problems per parameter instead when it is invalid.</summary>
    public static (DateOnly From, DateOnly To)? TryParse(string? from, string? to, out Dictionary<string, string[]> errors)
    {
        var query = AttendanceQuery.TryParse(null, null, null, from, to, null, out errors);
        Require(nameof(from), from, errors);
        Require(nameof(to), to, errors);
        return errors.Count > 0 || query is not { From: { } first, To: { } last } ? null : (first, last);
    }

    private static void Require(string name, string? value, Dictionary<string, string[]> errors)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            errors[name] = [$"{name} is required, written as {DateFormat}."];
        }
    }

    /// <summary>One row per month, department and status that has days, by month, department, then Hadir, Sakit, Cuti.</summary>
    public static AttendanceSummaryJson Count(IEnumerable<AttendanceRecord> records, DateOnly from, DateOnly to) =>
        new(
            from.ToString(DateFormat, CultureInfo.InvariantCulture),
            to.ToString(DateFormat, CultureInfo.InvariantCulture),
            [
                .. records
                    .Where(record => record.Tgl >= from && record.Tgl <= to)
                    .GroupBy(record => (Month: record.Tgl.ToString(MonthFormat, CultureInfo.InvariantCulture), record.Employee.Dept, record.Status))
                    .OrderBy(group => group.Key.Month, StringComparer.Ordinal)
                    .ThenBy(group => group.Key.Dept, StringComparer.Ordinal)
                    .ThenBy(group => Array.IndexOf(AttendanceRecord.Statuses, group.Key.Status))
                    .Select(group => new AttendanceSummaryRowJson(group.Key.Month, group.Key.Dept, group.Key.Status, group.Count())),
            ]);
}

/// <summary>Body of GET /api/attendance/summary.</summary>
internal sealed record AttendanceSummaryJson(string From, string To, IReadOnlyList<AttendanceSummaryRowJson> Rows);

/// <summary>Days of one status in one department in one month ("bulan" as yyyy-MM).</summary>
internal sealed record AttendanceSummaryRowJson(string Bulan, string Dept, string Status, int JumlahHari);
