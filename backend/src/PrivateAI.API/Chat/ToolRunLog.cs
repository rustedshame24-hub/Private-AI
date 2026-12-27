using PrivateAI.Chat.Application;

namespace PrivateAI.API.Chat;

/// <summary>Writes one log line per tool call: which tool of which source, its version, how long it took and how it ended.</summary>
internal sealed partial class ToolRunLog(ILogger<ToolRunLog> logger) : IToolRunLog
{
    // Enough to tell two versions apart, and to find the full one in GET /api/connectors.
    private const int VersionCharacters = 12;

    private const string UnknownTool = "(unknown tool)";

    public void Write(ToolRun run)
    {
        ArgumentNullException.ThrowIfNull(run);

        LogRun(
            run.Outcome == ToolRunOutcome.Succeeded ? LogLevel.Information : LogLevel.Warning,
            run.Source.Value,
            run.Tool?.Tool.Name ?? UnknownTool,
            run.Tool?.Version[..VersionCharacters] ?? "-",
            run.Outcome,
            (long)run.Duration.TotalMilliseconds);
        if (run.LeftOut.Count > 0)
        {
            LogLeftOut(run.Source.Value, run.Tool?.Tool.Name ?? UnknownTool, string.Join(", ", run.LeftOut));
        }
    }

    [LoggerMessage(EventId = 1, Message = "Tool {Source}/{Tool} (version {Version}): {Outcome} in {ElapsedMs} ms")]
    private partial void LogRun(LogLevel level, string source, string tool, string version, ToolRunOutcome outcome, long elapsedMs);

    // The names only: what the model filled in may be personal data.
    [LoggerMessage(EventId = 2, Level = LogLevel.Information, Message = "Tool {Source}/{Tool} ran without what the question does not mention: {Arguments}")]
    private partial void LogLeftOut(string source, string tool, string arguments);
}
