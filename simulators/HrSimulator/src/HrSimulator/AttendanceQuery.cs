using System.Globalization;

namespace HrSimulator;

/// <summary>
/// Filters of GET /api/attendance. All optional; together they narrow the list. Text matches ignore case:
/// nik and dept must match exactly, nama may be part of the name. Dates are yyyy-MM-dd and inclusive.
/// </summary>
internal sealed record AttendanceQuery(string? Nik, string? Nama, string? Dept, DateOnly? From, DateOnly? To, string? Status)
{
    private const string DateFormat = "yyyy-MM-dd";

    /// <summary>Reads the query string; returns the problems per parameter instead when it is invalid.</summary>
    public static AttendanceQuery? TryParse(
        string? nik, string? nama, string? dept, string? from, string? to, string? status, out Dictionary<string, string[]> errors)
    {
        errors = [];
        var fromDate = ParseDate(nameof(from), from, errors);
        var toDate = ParseDate(nameof(to), to, errors);
        if (fromDate > toDate)
        {
            errors[nameof(from)] = ["from must not be later than to."];
        }

        string? knownStatus = null;
        if (!string.IsNullOrWhiteSpace(status))
        {
            knownStatus = AttendanceRecord.Statuses.FirstOrDefault(
                candidate => string.Equals(candidate, status.Trim(), StringComparison.OrdinalIgnoreCase));
            if (knownStatus is null)
            {
                errors[nameof(status)] = [$"status must be one of: {string.Join(", ", AttendanceRecord.Statuses)}."];
            }
        }

        return errors.Count > 0
            ? null
            : new AttendanceQuery(Clean(nik), Clean(nama), Clean(dept), fromDate, toDate, knownStatus);
    }

    public IEnumerable<AttendanceRecord> Apply(IEnumerable<AttendanceRecord> records) =>
        records
            .Where(record => Nik is null || string.Equals(record.Employee.Nik, Nik, StringComparison.OrdinalIgnoreCase))
            .Where(record => Nama is null || record.Employee.Nama.Contains(Nama, StringComparison.OrdinalIgnoreCase))
            .Where(record => Dept is null || string.Equals(record.Employee.Dept, Dept, StringComparison.OrdinalIgnoreCase))
            .Where(record => From is null || record.Tgl >= From)
            .Where(record => To is null || record.Tgl <= To)
            .Where(record => Status is null || record.Status == Status)
            .OrderBy(record => record.Tgl)
            .ThenBy(record => record.Employee.Nik, StringComparer.Ordinal);

    private static DateOnly? ParseDate(string name, string? value, Dictionary<string, string[]> errors)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return null;
        }

        if (DateOnly.TryParseExact(value.Trim(), DateFormat, CultureInfo.InvariantCulture, DateTimeStyles.None, out var date))
        {
            return date;
        }

        errors[name] = [$"{name} must be a date written as {DateFormat}, for example 2026-12-01."];
        return null;
    }

    private static string? Clean(string? value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim();
}
