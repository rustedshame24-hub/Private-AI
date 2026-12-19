using System.Globalization;
using System.Text;

using PrivateAI.Application.Attendance;
using PrivateAI.Application.Chat;

namespace PrivateAI.Application.Employees;

/// <summary>
/// The HR system's employees as text for the model: one line per employee with every detail, so questions about
/// their education, city, age, join date or address are answered from the same lookup. Age and length of service are
/// worked out by the code, as a small model miscounts.
/// </summary>
internal static class EmployeeReport
{
    /// <summary>How a list of employees starts; the answer round's instructions look for it.</summary>
    public const string Heading = "The HR system lists ";

    private const string NotRecorded = "tidak tercatat";

    // Measured with qwen3:8b (2 of 2 at every temperature): with the employee number unlabelled, "saya mau data
    // employeenya nik,nama" read NIK as the national ID number, which the data has not, and got "tidak ditemukan".
    private const string NikMeaning = " (NIK is the company's employee number)";

    /// <summary>The employees of <paramref name="employees"/> that match the selection; the record count is theirs.</summary>
    public static ChatToolResult Build(IReadOnlyList<Employee> employees, EmployeeSelection selection, DateOnly today, AttendanceOptions options)
    {
        var (matching, withoutDate) = selection.Apply(employees, today);
        var text = new StringBuilder();
        if (matching.Count == 0)
        {
            text.AppendLine(selection.Describe() is { } who ? $"No employee in the HR system matches {who}." : "The HR system lists no employees.");
        }
        else
        {
            var noun = matching.Count == 1 ? "employee" : "employees";
            var described = selection.Describe();
            var filter = described is not null ? $" matching {described}" : string.Empty;
            text.AppendLine(CultureInfo.InvariantCulture, $"{Heading}{matching.Count} {noun}{filter}{NikMeaning}:");

            // Measured with llama3.1:8b: for "siapa karyawan yng kerja sudah lebih 2 tahun" it named only the 3 longest
            // serving of the 6 listed (3 of 3), also with a rule to name every one. A fact naming them all is copied.
            if (described is not null && matching.Count > 1 && matching.Count <= options.MaxEmployeesForModel)
            {
                text.AppendLine(CultureInfo.InvariantCulture,
                    $"All {matching.Count} of them match: {string.Join(", ", matching.Select(employee => employee.Name))}.");
            }
            foreach (var employee in matching.Take(options.MaxEmployeesForModel))
            {
                text.AppendLine(Line(employee, today));
            }

            if (matching.Count > options.MaxEmployeesForModel)
            {
                text.AppendLine(CultureInfo.InvariantCulture,
                    $"Only the first {options.MaxEmployeesForModel} of {matching.Count} employees are listed; ask the user to name a department or an employee.");
            }
        }

        if (withoutDate > 0)
        {
            text.AppendLine(CultureInfo.InvariantCulture,
                $"{withoutDate} more {(withoutDate == 1 ? "employee is" : "employees are")} left out: the HR system has no birth date or join date for them.");
        }

        return new ChatToolResult(text.ToString().TrimEnd(), Succeeded: true, matching.Count);
    }

    /// <summary>
    /// "- Budi Santoso (NIK K-001), Produksi; masa kerja 8 tahun (masuk kerja 2018-03-05); umur 38 tahun (lahir 1988-12-19);
    /// pendidikan S1; lulusan ...; kota Bekasi; alamat ...". The years the code worked out come first, before the dates.
    /// </summary>
    private static string Line(Employee employee, DateOnly today)
    {
        var service = employee.JoinDate is { } joined && joined <= today
            ? string.Create(CultureInfo.InvariantCulture, $"masa kerja {EmployeeYears.Between(joined, today)} tahun (masuk kerja {joined:yyyy-MM-dd})")
            : $"masuk kerja {Date(employee.JoinDate)}";
        var age = employee.BirthDate is { } born
            ? string.Create(CultureInfo.InvariantCulture, $"umur {EmployeeYears.Between(born, today)} tahun (lahir {born:yyyy-MM-dd})")
            : $"lahir {NotRecorded}";
        return $"- {employee.Name} (NIK {employee.EmployeeNumber}), {employee.Department}; {service}; {age}; pendidikan {employee.EducationLevel ?? NotRecorded}; " +
               $"lulusan {employee.Education ?? NotRecorded}; kota {employee.City ?? NotRecorded}; alamat {employee.Address ?? NotRecorded}";
    }

    private static string Date(DateOnly? date) => date?.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture) ?? NotRecorded;
}
