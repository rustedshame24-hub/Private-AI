using System.Globalization;

namespace PrivateAI.Application.Attendance;

/// <summary>
/// Reads the arguments a model sent to an attendance tool. Small models fill every field they are offered,
/// often with made-up values ("unknown", "semua"), so those are dropped instead of being used as filters.
/// </summary>
internal static class AttendanceArguments
{
    public const string Employee = "karyawan";
    public const string Department = "dept";
    public const string From = "dari";
    public const string To = "sampai";

    private const string DateFormat = "yyyy-MM-dd";

    // Names an earlier version of the tools used; models sometimes still pick them.
    private const string EmployeeNumberAlias = "nik";
    private const string EmployeeNameAlias = "nama";

    // Includes the parameters' own names: a model sometimes sends karyawan = "karyawan". And the generic words for
    // them: for "diagram batang per departemen" it sent dept = "departemen" besides per = "dept" (measured).
    private static readonly HashSet<string> Placeholders = new(StringComparer.OrdinalIgnoreCase)
    {
        "-", "*", "?", "unknown", "none", "null", "n/a", "na", "all", "any", "semua", "tidak ada", "tidak diketahui",
        Employee, Department, EmployeeNumberAlias, EmployeeNameAlias,
        "departemen", "department", "pegawai", "employee", "semua karyawan", "semua departemen",
    };

    // How a chart is split, put in a filter: dept = "per-departemen" for "per status kehadiran perdepartment" (measured).
    private static readonly HashSet<string> Splits = new(StringComparer.OrdinalIgnoreCase)
    {
        Employee, Department, "departemen", "department", "pegawai", "employee",
    };

    /// <summary>Turns the arguments into a lookup, or returns why they cannot be used (for the model to fix).</summary>
    public static AttendanceLookup? TryRead(
        IReadOnlyDictionary<string, string> arguments, AttendanceOptions options, out string? error)
    {
        error = null;
        if (!TryReadDate(arguments, From, out var from, ref error) | !TryReadDate(arguments, To, out var to, ref error))
        {
            return null;
        }

        if (from is null && to is null)
        {
            error = $"Give the dates: '{From}' and '{To}' as {DateFormat} (the same date for a single day).";
            return null;
        }

        var (first, last) = (from ?? to!.Value, to ?? from!.Value);
        if (first > last)
        {
            (first, last) = (last, first);
        }

        var days = last.DayNumber - first.DayNumber + 1;
        if (days > options.MaxRangeDays)
        {
            error = string.Create(CultureInfo.InvariantCulture,
                $"The range {first:yyyy-MM-dd} to {last:yyyy-MM-dd} is {days} days; ask for at most {options.MaxRangeDays} days.");
            return null;
        }

        var (employeeNumber, employeeName) = ReadEmployee(arguments);
        var department = Clean(arguments, Department);

        // A model sometimes repeats the department as the employee (karyawan = dept = "Gudang"), which finds nobody.
        if (department is not null && string.Equals(employeeName, department, StringComparison.OrdinalIgnoreCase))
        {
            employeeName = null;
        }

        return new AttendanceLookup(employeeNumber, employeeName, department, first, last);
    }

    /// <summary>An employee given with digits is an employee number, otherwise (part of) a name.</summary>
    private static (string? Number, string? Name) ReadEmployee(IReadOnlyDictionary<string, string> arguments)
    {
        if (Clean(arguments, Employee) is { } employee)
        {
            return employee.Any(char.IsAsciiDigit) ? (employee, null) : (null, employee);
        }

        return (Clean(arguments, EmployeeNumberAlias), Clean(arguments, EmployeeNameAlias));
    }

    private static bool TryReadDate(
        IReadOnlyDictionary<string, string> arguments, string name, out DateOnly? date, ref string? error)
    {
        date = null;
        if (Clean(arguments, name) is not { } text)
        {
            return true;
        }

        if (DateOnly.TryParseExact(text, DateFormat, CultureInfo.InvariantCulture, DateTimeStyles.None, out var parsed))
        {
            date = parsed;
            return true;
        }

        error = $"'{name}' must be a date written as {DateFormat}, for example 2026-12-01 (got '{text}').";
        return false;
    }

    private static string? Clean(IReadOnlyDictionary<string, string> arguments, string name) =>
        arguments.TryGetValue(name, out var value) && value.Trim() is { Length: > 0 } trimmed && !IsPlaceholder(trimmed)
            ? trimmed
            : null;

    private static bool IsPlaceholder(string value) =>
        Placeholders.Contains(value)
        || (value.StartsWith("per", StringComparison.OrdinalIgnoreCase) && Splits.Contains(value[3..].TrimStart(' ', '-')));
}
