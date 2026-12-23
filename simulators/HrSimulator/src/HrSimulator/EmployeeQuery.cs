namespace HrSimulator;

/// <summary>
/// Filters of GET /api/employees, matched like those of GET /api/attendance: all optional, ignoring case, nik, dept,
/// kota and pendidikan exactly, nama as part of the name.
/// </summary>
internal sealed record EmployeeQuery(string? Nik, string? Nama, string? Dept, string? Kota = null, string? Pendidikan = null)
{
    public IEnumerable<Employee> Apply(IEnumerable<Employee> employees) =>
        employees
            .Where(employee => Matches(Nik) is not { } nik || string.Equals(employee.Nik, nik, StringComparison.OrdinalIgnoreCase))
            .Where(employee => Matches(Nama) is not { } nama || employee.Nama.Contains(nama, StringComparison.OrdinalIgnoreCase))
            .Where(employee => Matches(Dept) is not { } dept || string.Equals(employee.Dept, dept, StringComparison.OrdinalIgnoreCase))
            .Where(employee => Matches(Kota) is not { } kota || string.Equals(employee.Kota, kota, StringComparison.OrdinalIgnoreCase))
            .Where(employee => Matches(Pendidikan) is not { } level || string.Equals(employee.Pendidikan, level, StringComparison.OrdinalIgnoreCase))
            .OrderBy(employee => employee.Nik, StringComparer.Ordinal);

    private static string? Matches(string? value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim();
}
