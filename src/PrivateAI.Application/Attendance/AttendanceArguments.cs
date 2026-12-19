using System.Globalization;
using System.Text.RegularExpressions;

namespace PrivateAI.Application.Attendance;

/// <summary>
/// Reads the arguments a model sent to an attendance tool. Small models fill every field they are offered,
/// often with made-up values ("unknown", "semua"), so those are dropped instead of being used as filters.
/// </summary>
internal static partial class AttendanceArguments
{
    public const string Employee = "karyawan";
    public const string Department = "dept";
    public const string City = "kota";
    public const string EducationLevel = "pendidikan";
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
        Employee, Department, City, EducationLevel, EmployeeNumberAlias, EmployeeNameAlias,
        "departemen", "department", "pegawai", "employee", "semua karyawan", "semua departemen", "semua kota", "semua pendidikan",
    };

    // How a chart is split, put in a filter: dept = "per-departemen" for "per status kehadiran perdepartment" (measured).
    private static readonly HashSet<string> Splits = new(StringComparer.OrdinalIgnoreCase)
    {
        Employee, Department, "departemen", "department", "pegawai", "employee",
    };

    // Whole words of a request, never of a name. Measured with llama3.1:8b for "saya mau data employeenya nik,nama" (2 of 2):
    // karyawan = "nik,nama" and karyawan = "saya mau data employeenya", so the HR system was asked for nobody.
    private static readonly HashSet<string> RequestWords = new(StringComparer.OrdinalIgnoreCase)
    {
        "nik", "nama", "name", "data", "karyawan", "karyawannya", "pegawai", "employee", "employees", "employeenya",
        "dept", "departemen", "department", "semua", "all", "daftar", "list",
    };

    /// <summary>Turns the arguments into a lookup, or returns why they cannot be used (for the model to fix).</summary>
    public static AttendanceLookup? TryRead(
        IReadOnlyDictionary<string, string> arguments, AttendanceOptions options, out string? error)
    {
        if (TryReadRange(arguments, options.MaxRangeDays, whenNotGiven: null, out error) is not { } range)
        {
            return null;
        }

        var who = ReadEmployees(arguments);
        return new AttendanceLookup(who.EmployeeNumber, who.EmployeeName, who.Department, range.First, range.Last);
    }

    /// <summary>
    /// The days from <see cref="From"/> to <see cref="To"/>: one date alone is that single day, and dates in the wrong
    /// order are swapped. Without either date the range is <paramref name="whenNotGiven"/>, or an error when that is null.
    /// </summary>
    public static (DateOnly First, DateOnly Last)? TryReadRange(
        IReadOnlyDictionary<string, string> arguments, int maxDays, DateOnly? whenNotGiven, out string? error)
    {
        error = null;
        if (!TryReadDate(arguments, From, out var from, ref error) | !TryReadDate(arguments, To, out var to, ref error))
        {
            return null;
        }

        if (from is null && to is null)
        {
            if (whenNotGiven is { } day)
            {
                return (day, day);
            }

            error = $"Give the dates: '{From}' and '{To}' as {DateFormat} (the same date for a single day).";
            return null;
        }

        var (first, last) = (from ?? to!.Value, to ?? from!.Value);
        if (first > last)
        {
            (first, last) = (last, first);
        }

        var days = last.DayNumber - first.DayNumber + 1;
        if (days > maxDays)
        {
            error = string.Create(CultureInfo.InvariantCulture,
                $"The range {first:yyyy-MM-dd} to {last:yyyy-MM-dd} is {days} days; ask for at most {maxDays} days.");
            return null;
        }

        return (first, last);
    }

    /// <summary>Who to look up (employee, department, city, education level), without dates; made-up values count as not given.</summary>
    public static EmployeeLookup ReadEmployees(IReadOnlyDictionary<string, string> arguments)
    {
        var (employeeNumber, employeeName) = ReadEmployee(arguments);
        var department = Clean(arguments, Department);

        // A model sometimes repeats the department as the employee (karyawan = dept = "Gudang"), which finds nobody.
        if (department is not null && string.Equals(employeeName, department, StringComparison.OrdinalIgnoreCase))
        {
            employeeName = null;
        }

        return new EmployeeLookup(employeeNumber, employeeName, department, ReadCity(arguments), Clean(arguments, EducationLevel));
    }

    /// <summary>The city without a leading "kota" ("Kota Bekasi" is Bekasi), as the HR system writes only the name.</summary>
    private static string? ReadCity(IReadOnlyDictionary<string, string> arguments) =>
        Clean(arguments, City) is { } city && CityPrefix().Replace(city, string.Empty) is { Length: > 0 } name ? name : null;

    /// <summary>
    /// An employee given with digits is an employee number, otherwise (part of) a name. A "name" holding a word of
    /// the request ("nik,nama", "saya mau data employeenya") names nobody, so it counts as not given.
    /// </summary>
    private static (string? Number, string? Name) ReadEmployee(IReadOnlyDictionary<string, string> arguments)
    {
        if (Clean(arguments, Employee) is { } employee)
        {
            return employee.Any(char.IsAsciiDigit) ? (employee, null) : (null, AsName(employee));
        }

        return (Clean(arguments, EmployeeNumberAlias), Clean(arguments, EmployeeNameAlias) is { } name ? AsName(name) : null);
    }

    private static string? AsName(string value) =>
        Word().Matches(value).Any(word => RequestWords.Contains(word.Value)) ? null : value;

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

    /// <summary>The argument trimmed, or null when it is missing, empty or a made-up value such as "semua" or "none".</summary>
    public static string? Value(IReadOnlyDictionary<string, string> arguments, string name) => Clean(arguments, name);

    private static string? Clean(IReadOnlyDictionary<string, string> arguments, string name) =>
        arguments.TryGetValue(name, out var value) && value.Trim() is { Length: > 0 } trimmed && !IsPlaceholder(trimmed)
            ? trimmed
            : null;

    [GeneratedRegex(@"\p{L}+")]
    private static partial Regex Word();

    [GeneratedRegex(@"^kota\s+", RegexOptions.IgnoreCase)]
    private static partial Regex CityPrefix();

    private static bool IsPlaceholder(string value) =>
        Placeholders.Contains(value)
        || (value.StartsWith("per", StringComparison.OrdinalIgnoreCase) && Splits.Contains(value[3..].TrimStart(' ', '-')));
}
