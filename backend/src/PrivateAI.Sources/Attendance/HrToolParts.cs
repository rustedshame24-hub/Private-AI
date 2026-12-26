using PrivateAI.SharedKernel.Chat;
using PrivateAI.SharedKernel.Tools;
using PrivateAI.Sources.Querying;
using PrivateAI.Sources.Connectors;

namespace PrivateAI.Sources.Attendance;

/// <summary>
/// What the HR tools share, the attendance tools (<see cref="AttendanceToolbox"/>) and the employee tools
/// (<see cref="Employees.EmployeeToolbox"/>): the room their definitions take and the answer round's rule for a chart.
/// </summary>
internal static class HrToolParts
{
    /// <summary>The system the data comes from, as shown to the user.</summary>
    public const string SystemName = "sistem HR";

    // JSON schema wrapping the tool definitions when the model server sends them to the model.
    public const int DefinitionFrameTokens = 120;

    // Room for the lines around a tool's result.
    public const int ResultFrameTokens = 100;

    /// <summary>The call to the help tool, which takes no arguments, when the message only asks what can be asked.</summary>
    public static ChatToolCall? HelpCall(string helpTool, string message) =>
        HelpQuestion.Is(message) ? new ChatToolCall(helpTool, new Dictionary<string, string>()) : null;

    /// <summary>Tokens the tools' names, descriptions and parameters take in the model's context window.</summary>
    public static int DefinitionTokens(IEnumerable<ChatTool> tools) =>
        TokenEstimate.Of(string.Concat(tools.Select(tool =>
            tool.Name + tool.Description + string.Concat(tool.Parameters.Select(parameter => parameter.Name + parameter.Description)))))
        + DefinitionFrameTokens;

    /// <summary>The HR tools only ask the HR system for data; none of them can change it.</summary>
    public static IReadOnlyList<CatalogTool> Catalog(IEnumerable<ChatTool> tools) =>
        [.. tools.Select(tool => new CatalogTool(tool, ToolEffect.ReadsData, ToolDefinitionHash.Compute(tool)))];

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
