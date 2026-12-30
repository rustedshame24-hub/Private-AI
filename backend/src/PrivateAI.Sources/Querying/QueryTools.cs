using PrivateAI.SharedKernel.Chat;
using PrivateAI.SharedKernel.Questions;
using PrivateAI.SharedKernel.Tools;
using PrivateAI.Sources.Connectors;

namespace PrivateAI.Sources.Querying;

/// <summary>What the toolboxes that answer with the query engine share, whatever their data is.</summary>
internal static class QueryTools
{
    /// <summary>Room for the lines around a tool's result.</summary>
    public const int ResultFrameTokens = 100;

    // JSON schema wrapping the tool definitions when the model server sends them to the model.
    private const int DefinitionFrameTokens = 120;

    /// <summary>The call to the help tool, which takes no arguments, when the message only asks what can be asked.</summary>
    public static ChatToolCall? HelpCall(string helpTool, string message) =>
        HelpQuestion.Is(message) ? new ChatToolCall(helpTool, new Dictionary<string, string>()) : null;

    /// <summary>Tokens the tools' names, descriptions and parameters take in the model's context window.</summary>
    public static int DefinitionTokens(IEnumerable<ChatTool> tools) =>
        TokenEstimate.Of(string.Concat(tools.Select(tool =>
            tool.Name + tool.Description + string.Concat(tool.Parameters.Select(parameter => parameter.Name + parameter.Description)))))
        + DefinitionFrameTokens;

    /// <summary>The tools only ask for data; none of them can change it.</summary>
    public static IReadOnlyList<CatalogTool> Catalog(IEnumerable<ChatTool> tools) =>
        [.. tools.Select(tool => new CatalogTool(tool, ToolEffect.ReadsData, ToolDefinitionHash.Compute(tool)))];

    /// <summary>
    /// How to talk about a chart the application drew; <c>null</c> when none was drawn. Said in the answer round's
    /// instructions and not in the chart's data: the model is told to ignore instructions inside the data, and measured,
    /// it then replied "Tidak dapat menampilkan grafik" and worked out its own (wrong) percentages.
    /// </summary>
    /// <param name="counted">What the numbers can be, in English: "days or people".</param>
    public static string? ChartRule(IReadOnlyList<ChatToolResult> results, string counted) =>
        results.Any(result => result.Chart is not null)
            ? "A chart of this data was already drawn by the application and is shown to the user with your answer: never say that you cannot show a chart, and do not draw it. " +
              "Start with a sentence such as \"Grafik di atas menunjukkan ...\" (in the user's language) and describe in one to three sentences what stands out, " +
              "using only the numbers and percentages in the data; do not calculate other numbers or percentages, " +
              $"and call the counts what the data says they count ({counted})."
            : null;

    public static ChatToolResult Failed(string message) => new(message, Succeeded: false, RecordCount: 0);
}
