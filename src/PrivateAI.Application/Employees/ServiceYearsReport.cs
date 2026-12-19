using System.Globalization;
using System.Text;
using PrivateAI.Application.Attendance;
using PrivateAI.Application.Chat;
using PrivateAI.Domain.Conversations;

namespace PrivateAI.Application.Employees;

/// <summary>
/// Employees counted per length of service (masa kerja) for the model: how many have worked here 0, 1, 2, ... whole
/// years on <c>today</c>, and a chart of those counts when one was asked for. The code counts, as a small model
/// miscounts; every year up to the longest gets a line, so "berapa yang 1 tahun?" is answered from a line saying 0
/// rather than from a missing one.
/// </summary>
internal static class ServiceYearsReport
{
    /// <summary>How the counts start; the answer round's instructions look for it.</summary>
    public const string Heading = "Employees per length of service (masa kerja";

    private const string Title = "Jumlah karyawan per masa kerja";
    private const string Series = "Karyawan";

    /// <param name="kind">The chart asked for; null for the counts alone.</param>
    public static ChatToolResult Build(
        IReadOnlyList<Employee> employees, EmployeeLookup lookup, DateOnly today, ChartKind? kind, AttendanceOptions options)
    {
        if (employees.Count == 0)
        {
            return EmployeeReport.Build(employees, new EmployeeSelection(lookup), today, options);
        }

        var perYear = CountPerYear(employees, today);
        var counts = Counts(employees, lookup, today, perYear, options);
        if (kind is null || perYear.Count == 0)
        {
            return new ChatToolResult(counts, Succeeded: true, employees.Count);
        }

        var (chart, note) = Chart(perYear, kind.Value);
        var drawn = $"{note}A {(chart.Kind == ChartKind.Pie ? "pie" : "bar")} chart \"{Title}\" of the counts below was drawn for the user.";
        return new ChatToolResult($"{drawn}\n{counts}", Succeeded: true, employees.Count, chart);
    }

    /// <summary>The employees serving on <paramref name="today"/> per whole year of service, in number order.</summary>
    private static Dictionary<int, List<Employee>> CountPerYear(IReadOnlyList<Employee> employees, DateOnly today) =>
        employees.Where(employee => employee.JoinDate is { } joined && joined <= today)
            .GroupBy(employee => EmployeeYears.Between(employee.JoinDate!.Value, today))
            .ToDictionary(group => group.Key, group => group.OrderBy(employee => employee.EmployeeNumber, StringComparer.Ordinal).ToList());

    private static string Counts(
        IReadOnlyList<Employee> employees, EmployeeLookup lookup, DateOnly today, Dictionary<int, List<Employee>> perYear, AttendanceOptions options)
    {
        var withNames = employees.Count <= options.MaxEmployeesForModel;
        var where = lookup.Department is { } department ? $" in department {department}" : string.Empty;
        var text = new StringBuilder().AppendLine(CultureInfo.InvariantCulture,
            $"{Heading}: whole years from the join date to {today:yyyy-MM-dd}){where}, {employees.Count} in total:");
        for (var years = 0; years <= Longest(perYear); years++)
        {
            text.AppendLine(CultureInfo.InvariantCulture, $"- {years} tahun: {Counted(perYear.GetValueOrDefault(years) ?? [], withNames)}");
        }

        AppendApart(text, "Join date not recorded", [.. employees.Where(employee => employee.JoinDate is null)], withNames);
        AppendApart(text, "Joining after today", [.. employees.Where(employee => employee.JoinDate > today)], withNames);
        if (!withNames)
        {
            text.AppendLine(CultureInfo.InvariantCulture, $"Names are left out: there are more than {options.MaxEmployeesForModel} employees.");
        }

        return text.ToString().TrimEnd();
    }

    /// <summary>
    /// Bars for every year up to the longest, or pie slices for the years someone has served. A pie of more slices than
    /// the UI's colours keep apart is drawn as bars, and the note says so.
    /// </summary>
    private static (MessageChart Chart, string Note) Chart(Dictionary<int, List<Employee>> perYear, ChartKind kind)
    {
        var served = perYear.Keys.Order().ToList();
        var note = string.Empty;
        if (kind == ChartKind.Pie && served.Count > AttendanceChart.MaxPieSlices)
        {
            note = string.Create(CultureInfo.InvariantCulture, $"A pie chart would have {served.Count} slices, so a bar chart was drawn.\n");
            kind = ChartKind.Bar;
        }

        var years = kind == ChartKind.Pie ? served : [.. Enumerable.Range(0, Longest(perYear) + 1)];
        var chart = new MessageChart(
            kind,
            Title,
            [.. years.Select(year => string.Create(CultureInfo.InvariantCulture, $"{year} tahun"))],
            [new ChartSeries(Series, [.. years.Select(year => perYear.GetValueOrDefault(year)?.Count ?? 0)])]);
        return (chart, note);
    }

    private static int Longest(Dictionary<int, List<Employee>> perYear) => perYear.Count == 0 ? -1 : perYear.Keys.Max();

    private static void AppendApart(StringBuilder text, string label, IReadOnlyList<Employee> employees, bool withNames)
    {
        if (employees.Count > 0)
        {
            text.AppendLine(CultureInfo.InvariantCulture, $"{label}: {Counted(employees, withNames)}.");
        }
    }

    /// <summary>"2 karyawan (Budi Santoso, NIK K-001; Siti Aminah, NIK K-002)", or "2 karyawan" without names.</summary>
    private static string Counted(IReadOnlyList<Employee> employees, bool withNames) =>
        withNames && employees.Count > 0
            ? string.Create(CultureInfo.InvariantCulture,
                $"{employees.Count} karyawan ({string.Join("; ", employees.Select(employee => $"{employee.Name}, NIK {employee.EmployeeNumber}"))})")
            : string.Create(CultureInfo.InvariantCulture, $"{employees.Count} karyawan");
}
