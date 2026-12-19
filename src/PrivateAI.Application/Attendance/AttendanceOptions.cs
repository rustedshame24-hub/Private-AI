using System.ComponentModel.DataAnnotations;

namespace PrivateAI.Application.Attendance;

/// <summary>Settings from the "Attendance" section of appsettings.json; validated when the API starts.</summary>
public sealed class AttendanceOptions
{
    public const string SectionName = "Attendance";

    /// <summary>Clocking in after this time counts as late (exactly this time is not late).</summary>
    public TimeOnly LateAfter { get; set; } = new(8, 0);

    /// <summary>Longest date range one tool call may ask for, so a vague question cannot pull years of data.</summary>
    [Range(1, 366)]
    public int MaxRangeDays { get; set; } = 62;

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
