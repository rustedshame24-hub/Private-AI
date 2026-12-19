using System.Globalization;
using System.Text;

using PrivateAI.Application.Attendance;
using PrivateAI.Application.Chat;

namespace PrivateAI.Application.Employees;

/// <summary>
/// The employees' birthdays (ulang tahun) in a period, for the model: one line per birthday with the age turned, worked
/// out by the code. A small model compares dates and counts years unreliably, so it only copies these lines.
/// </summary>
internal static class BirthdayReport
{
    /// <summary>How a list of birthdays starts; the answer round's instructions look for it.</summary>
    public const string Heading = "Birthdays (ulang tahun) ";

    /// <summary>The longest period that can be asked for: a whole year, so every birthday comes up once.</summary>
    public const int MaxDays = 366;

    public static ChatToolResult Build(
        IReadOnlyList<Employee> employees, EmployeeLookup lookup, DateOnly first, DateOnly last, DateOnly today, AttendanceOptions options)
    {
        if (employees.Count == 0)
        {
            return EmployeeReport.Build(employees, new EmployeeSelection(lookup), today, options);
        }

        var birthdays = employees
            .Where(employee => employee.BirthDate is not null)
            .SelectMany(employee => Birthdays(employee.BirthDate!.Value, first, last).Select(day => (Day: day, Employee: employee)))
            .OrderBy(birthday => birthday.Day)
            .ThenBy(birthday => birthday.Employee.EmployeeNumber, StringComparer.Ordinal)
            .ToList();

        var period = first != last ? $"from {first:yyyy-MM-dd} to {last:yyyy-MM-dd}"
            : first == today ? $"today ({first:yyyy-MM-dd})"
            : $"on {first:yyyy-MM-dd}";
        var where = lookup.Department is { } department ? $" in department {department}" : string.Empty;
        var text = new StringBuilder();
        if (birthdays.Count == 0)
        {
            text.AppendLine(CultureInfo.InvariantCulture, $"No employee{where} has a birthday {period}.");
        }
        else
        {
            text.AppendLine(CultureInfo.InvariantCulture, $"{Heading}{period}{where}: {birthdays.Count} karyawan:");
            foreach (var (day, employee) in birthdays.Take(options.MaxEmployeesForModel))
            {
                var born = employee.BirthDate!.Value;
                text.AppendLine(CultureInfo.InvariantCulture,
                    $"- {day:yyyy-MM-dd}: {employee.Name} (NIK {employee.EmployeeNumber}), {employee.Department}; ulang tahun ke-{day.Year - born.Year} (lahir {born:yyyy-MM-dd})");
            }

            if (birthdays.Count > options.MaxEmployeesForModel)
            {
                text.AppendLine(CultureInfo.InvariantCulture,
                    $"Only the first {options.MaxEmployeesForModel} of {birthdays.Count} birthdays are listed; ask the user for a shorter period.");
            }
        }

        var withoutDate = employees.Count(employee => employee.BirthDate is null);
        if (withoutDate > 0)
        {
            text.AppendLine(CultureInfo.InvariantCulture, $"Birth date not recorded for {withoutDate} karyawan.");
        }

        return new ChatToolResult(text.ToString().TrimEnd(), Succeeded: true, birthdays.Count);
    }

    /// <summary>The birthdays from <paramref name="first"/> to <paramref name="last"/>; 29 February falls on 28 February in other years.</summary>
    private static IEnumerable<DateOnly> Birthdays(DateOnly born, DateOnly first, DateOnly last)
    {
        for (var year = first.Year; year <= last.Year; year++)
        {
            var birthday = born.AddYears(year - born.Year);
            if (birthday > born && birthday >= first && birthday <= last)
            {
                yield return birthday;
            }
        }
    }
}
