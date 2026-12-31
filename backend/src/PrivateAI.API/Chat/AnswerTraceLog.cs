using PrivateAI.Chat.Application;

namespace PrivateAI.API.Chat;

/// <summary>Writes one log line for a question whose trace is lost. The line's own id is that of the question.</summary>
internal sealed partial class AnswerTraceLog(ILogger<AnswerTraceLog> logger) : IAnswerTraceLog
{
    [LoggerMessage(EventId = 1, Level = LogLevel.Warning, Message = "Why this question has no answer could not be saved")]
    public partial void NotSaved(Exception failure);
}
