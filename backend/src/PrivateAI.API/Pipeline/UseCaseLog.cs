namespace PrivateAI.API.Pipeline;

/// <summary>
/// The log lines of the pipeline. They name the use case, its time and how it ended; never the message, a validator's
/// error or an exception's message, which may hold personal data.
/// </summary>
internal static partial class UseCaseLog
{
    [LoggerMessage(EventId = 1, Message = "{Module} {UseCase} finished in {ElapsedMs} ms")]
    public static partial void Finished(ILogger logger, LogLevel level, string module, string useCase, long elapsedMs);

    [LoggerMessage(EventId = 2, Message = "{Module} {UseCase} finished in {ElapsedMs} ms, first update after {FirstUpdateMs} ms")]
    public static partial void StreamFinished(
        ILogger logger, LogLevel level, string module, string useCase, long elapsedMs, long firstUpdateMs);

    [LoggerMessage(EventId = 3, Level = LogLevel.Information, Message = "{Module} {UseCase} refused in {ElapsedMs} ms: invalid {Field}")]
    public static partial void Refused(ILogger logger, string module, string useCase, long elapsedMs, string field);

    [LoggerMessage(EventId = 4, Level = LogLevel.Information, Message = "{Module} {UseCase} cancelled after {ElapsedMs} ms")]
    public static partial void Cancelled(ILogger logger, string module, string useCase, long elapsedMs);

    [LoggerMessage(EventId = 5, Level = LogLevel.Information, Message = "{Module} {UseCase} left unfinished after {ElapsedMs} ms")]
    public static partial void LeftUnfinished(ILogger logger, string module, string useCase, long elapsedMs);

    [LoggerMessage(EventId = 6, Level = LogLevel.Warning, Message = "{Module} {UseCase} failed after {ElapsedMs} ms: {ExceptionType}")]
    public static partial void Failed(ILogger logger, string module, string useCase, long elapsedMs, string exceptionType);
}
