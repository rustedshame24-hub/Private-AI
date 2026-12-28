using PrivateAI.Chat.Application;

namespace PrivateAI.API.Chat;

/// <summary>Writes one log line per rewritten follow-up: whether it was used, and what kind of problem it had.</summary>
internal sealed partial class RewriteLog(ILogger<RewriteLog> logger) : IRewriteLog
{
    public void Write(RewriteRun run)
    {
        ArgumentNullException.ThrowIfNull(run);

        LogRewrite(run.Outcome, run.Problems.Count == 0 ? "none" : string.Join(", ", run.Problems.Distinct()));
    }

    [LoggerMessage(EventId = 1, Level = LogLevel.Information, Message = "Follow-up rewritten: {Outcome} (problems: {Problems})")]
    private partial void LogRewrite(RewriteOutcome outcome, string problems);
}
