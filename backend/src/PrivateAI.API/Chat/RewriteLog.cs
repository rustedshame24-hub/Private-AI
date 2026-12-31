using PrivateAI.Chat.Application;
using PrivateAI.Chat.Domain;

namespace PrivateAI.API.Chat;

/// <summary>
/// Writes one log line per message after a question about data: what it was taken for, whether the model completed it, and what
/// was wrong with a rewrite.
/// </summary>
internal sealed partial class RewriteLog(ILogger<RewriteLog> logger) : IRewriteLog
{
    public void Write(RewriteRun run)
    {
        ArgumentNullException.ThrowIfNull(run);

        LogMessage(run.Kind, run.Outcome, run.Problems.Count == 0 ? "none" : string.Join(", ", run.Problems.Distinct()), run.AskedBack);
    }

    [LoggerMessage(EventId = 1, Level = LogLevel.Information, Message = "Message read as {Kind}; rewrite: {Outcome} (problems: {Problems}); asked back: {AskedBack}")]
    private partial void LogMessage(MessageKind kind, RewriteOutcome outcome, string problems, bool askedBack);
}
