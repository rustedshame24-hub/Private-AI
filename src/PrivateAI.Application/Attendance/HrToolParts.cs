using PrivateAI.Application.Chat;

namespace PrivateAI.Application.Attendance;

/// <summary>
/// What the HR tools share, the attendance tools (<see cref="AttendanceToolbox"/>) and the employee tools
/// (<see cref="Employees.EmployeeToolbox"/>): their common arguments and the answer round's rule for a chart.
/// </summary>
internal static class HrToolParts
{
    // No sample values in the descriptions: a small model copies them into lookups about everyone (measured).
    public static readonly ChatToolParameter Employee = new(AttendanceArguments.Employee,
        "Employee number (nik) or name, exactly as the user wrote it, keeping leading zeros. " +
        "Leave it out when the user did not name an employee.",
        Required: false);

    public static readonly ChatToolParameter Department = new(AttendanceArguments.Department,
        "Department name as the user wrote it. Leave it out when the user did not name a department.",
        Required: false);

    public static readonly ChatToolParameter From = new(AttendanceArguments.From, "First day, written as yyyy-MM-dd.", Required: true);

    public static readonly ChatToolParameter To = new(AttendanceArguments.To,
        "Last day, written as yyyy-MM-dd. For a single day use the same date as dari.", Required: true);

    // JSON schema wrapping the tool definitions when the model server sends them to the model.
    public const int DefinitionFrameTokens = 120;

    // Room for the lines around a tool's result.
    public const int ResultFrameTokens = 100;

    /// <summary>Tokens the tools' names, descriptions and parameters take in the model's context window.</summary>
    public static int DefinitionTokens(IEnumerable<ChatTool> tools) =>
        ChatContext.EstimateTokens(string.Concat(tools.Select(tool =>
            tool.Name + tool.Description + string.Concat(tool.Parameters.Select(parameter => parameter.Name + parameter.Description)))))
        + DefinitionFrameTokens;

    /// <summary>
    /// How to talk about a chart the application drew, only when one was drawn. Said in the answer round's instructions
    /// and not in the chart's data: the model is told to ignore instructions inside the data, and measured, it then
    /// replied "Tidak dapat menampilkan grafik" and worked out its own (wrong) percentages.
    /// </summary>
    public static string ChartRule(IReadOnlyList<ChatToolResult> results) =>
        results.Any(result => result.Chart is not null)
            ? "\n- A chart of this data was already drawn by the application and is shown to the user with your answer: never say that you cannot show a chart, and do not draw it. " +
              "Start with a sentence such as \"Grafik di atas menunjukkan ...\" (in the user's language) and describe in one to three sentences what stands out, " +
              "using only the numbers and percentages in the data; do not calculate other numbers or percentages, " +
              "and call the counts what the data says they count (days or employees)."
            : string.Empty;

    public static ChatToolResult Failed(string message) => new(message, Succeeded: false, RecordCount: 0);
}
