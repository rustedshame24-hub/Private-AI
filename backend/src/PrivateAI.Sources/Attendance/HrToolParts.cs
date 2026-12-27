using PrivateAI.SharedKernel.Tools;
using PrivateAI.Sources.Querying;

namespace PrivateAI.Sources.Attendance;

/// <summary>
/// What the attendance tools (<see cref="AttendanceToolbox"/>) say about the HR system, besides what tools over any data
/// have (<see cref="QueryTools"/>).
/// </summary>
internal static class HrToolParts
{
    /// <summary>The system the data comes from, as shown to the user.</summary>
    public const string SystemName = "sistem HR";

    /// <summary>The answer round's rule for a chart, on a line of its own; empty when none was drawn.</summary>
    public static string ChartRule(IReadOnlyList<ChatToolResult> results) =>
        QueryTools.ChartRule(results, "days or employees") is { } rule ? $"\n- {rule}" : string.Empty;
}
