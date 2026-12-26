using System.ComponentModel.DataAnnotations;

namespace PrivateAI.Sources.Attendance;

/// <summary>Settings from the "Attendance" section of appsettings.json; validated when the API starts.</summary>
public sealed class AttendanceOptions
{
    public const string SectionName = "Attendance";

    /// <summary>
    /// Clocking in after this time counts as late (exactly this time is not late). Set from the customer's folder
    /// (customer.json), not in appsettings.
    /// </summary>
    public TimeOnly LateAfter { get; set; } = new(8, 0);

    /// <summary>
    /// From this many calendar months a period is answered from the HR system's counts per month, department and
    /// status, not from every employee's days: a year of days of thousands of employees is too much to fetch for one
    /// question. Shorter periods have every detail (who, late, clock times, employee data).
    /// </summary>
    [Range(2, 120)]
    public int SummaryFromMonths { get; set; } = 4;

    /// <summary>Most calendar months one question may cover; longer periods are refused.</summary>
    [Range(1, 120)]
    public int MaxRangeMonths { get; set; } = 24;

    /// <summary>Most records listed for the model; more would crowd its context window.</summary>
    [Range(1, 500)]
    public int MaxRecordsForModel { get; set; } = 40;

    /// <summary>
    /// Most slices or bars in one chart. Each is also a line for the model, and more would not be readable;
    /// a chart that needs more is refused and the model asks the user to narrow the question.
    /// </summary>
    [Range(1, 500)]
    public int MaxChartCategories { get; set; } = 40;

    /// <summary>
    /// Most employees listed for the model, with their details (about twice as long as an attendance line); more
    /// are counted, and the model asks the user to name a department or an employee.
    /// </summary>
    [Range(1, 500)]
    public int MaxEmployeesForModel { get; set; } = 20;
}
