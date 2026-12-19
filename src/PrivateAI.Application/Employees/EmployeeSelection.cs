using PrivateAI.Application.Attendance;

namespace PrivateAI.Application.Employees;

/// <summary>
/// The employees the model asked for: the filters the HR system applies (<see cref="Lookup"/>), and the age and length
/// of service in whole years, which the code works out from the birth and join dates on today's date.
/// </summary>
internal sealed record EmployeeSelection(EmployeeLookup Lookup, YearsRange? Age = null, YearsRange? Service = null)
{
    public const string AgeArgument = "umur";
    public const string ServiceArgument = "masa_kerja";

    /// <summary>The selection, or null with why it cannot be used (for the model to fix) when a comparison is unreadable.</summary>
    public static EmployeeSelection? TryRead(IReadOnlyDictionary<string, string> arguments, out string? error)
    {
        error = null;
        var age = ReadYears(arguments, AgeArgument, ref error);
        var service = ReadYears(arguments, ServiceArgument, ref error);
        return error is null ? new EmployeeSelection(AttendanceArguments.ReadEmployees(arguments), age, service) : null;
    }

    /// <summary>
    /// The employees within the age and length of service asked for, in the HR system's order, and how many were left
    /// out because the HR system has no birth or join date for them (or they join later).
    /// </summary>
    public (IReadOnlyList<Employee> Matching, int WithoutDate) Apply(IReadOnlyList<Employee> employees, DateOnly today)
    {
        var matching = new List<Employee>();
        var withoutDate = 0;
        foreach (var employee in employees)
        {
            var age = employee.BirthDate is { } born ? EmployeeYears.Between(born, today) : (int?)null;
            var service = employee.JoinDate is { } joined && joined <= today ? EmployeeYears.Between(joined, today) : (int?)null;
            if ((Age is not null && age is null) || (Service is not null && service is null))
            {
                withoutDate++;
            }
            else if ((Age is null || Age.Contains(age!.Value)) && (Service is null || Service.Contains(service!.Value)))
            {
                matching.Add(employee);
            }
        }

        return (matching, withoutDate);
    }

    /// <summary>"department Gudang and age (umur) 51 years or more", or null without filters.</summary>
    public string? Describe()
    {
        var parts = new List<string>();
        Add(parts, "employee number", Lookup.EmployeeNumber);
        if (Lookup.EmployeeName is { } name)
        {
            parts.Add($"the name '{name}'");
        }

        Add(parts, "department", Lookup.Department);
        Add(parts, "city (kota)", Lookup.City);
        Add(parts, "education level (pendidikan)", Lookup.EducationLevel);
        Add(parts, "age (umur)", Age?.Describe());
        Add(parts, "length of service (masa kerja)", Service?.Describe());
        return parts.Count == 0 ? null : string.Join(" and ", parts);
    }

    private static void Add(List<string> parts, string label, string? value)
    {
        if (value is not null)
        {
            parts.Add($"{label} {value}");
        }
    }

    private static YearsRange? ReadYears(IReadOnlyDictionary<string, string> arguments, string name, ref string? error)
    {
        if (AttendanceArguments.Value(arguments, name) is not { } text)
        {
            return null;
        }

        if (YearsRange.Parse(text) is { } range)
        {
            return range;
        }

        error ??= $"'{name}' must be whole years with a comparison, like >50, <30, >=40 or 30-40 (got '{text}').";
        return null;
    }
}
