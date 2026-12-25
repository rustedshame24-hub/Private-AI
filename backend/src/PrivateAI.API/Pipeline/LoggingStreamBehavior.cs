using System.Diagnostics;
using System.Runtime.CompilerServices;
using Mediator;

namespace PrivateAI.API.Pipeline;

/// <summary>
/// Logs every streamed command and query once, when the stream ends, with the time until its first update. Updates
/// are passed on as they come. A reader that stops halfway ends the handler's stream as well, so its cleanup runs.
/// </summary>
internal sealed class LoggingStreamBehavior<TMessage, TResponse>(ILogger<LoggingStreamBehavior<TMessage, TResponse>> logger)
    : IStreamPipelineBehavior<TMessage, TResponse>
    where TMessage : notnull, IStreamMessage
{
    public async IAsyncEnumerable<TResponse> Handle(
        TMessage message, StreamHandlerDelegate<TMessage, TResponse> next, [EnumeratorCancellation] CancellationToken cancellationToken)
    {
        var timer = Stopwatch.StartNew();
        long? firstUpdateMs = null;
        var ended = false;
        await using var updates = next(message, cancellationToken).GetAsyncEnumerator(cancellationToken);
        try
        {
            while (true)
            {
                bool hasNext;
                try
                {
                    hasNext = await updates.MoveNextAsync();
                }
                catch (Exception exception)
                {
                    ended = true;
                    LogFailure(exception, timer.ElapsedMilliseconds, cancellationToken);
                    throw;
                }

                if (!hasNext)
                {
                    ended = true;
                    UseCaseLog.StreamFinished(
                        logger,
                        UseCase<TMessage>.Level,
                        UseCase<TMessage>.Module,
                        UseCase<TMessage>.Name,
                        timer.ElapsedMilliseconds,
                        firstUpdateMs ?? timer.ElapsedMilliseconds);
                    yield break;
                }

                firstUpdateMs ??= timer.ElapsedMilliseconds;
                yield return updates.Current;
            }
        }
        finally
        {
            if (!ended)
            {
                UseCaseLog.LeftUnfinished(logger, UseCase<TMessage>.Module, UseCase<TMessage>.Name, timer.ElapsedMilliseconds);
            }
        }
    }

    private void LogFailure(Exception exception, long elapsedMs, CancellationToken cancellationToken)
    {
        if (exception is OperationCanceledException && cancellationToken.IsCancellationRequested)
        {
            UseCaseLog.Cancelled(logger, UseCase<TMessage>.Module, UseCase<TMessage>.Name, elapsedMs);
        }
        else
        {
            UseCaseLog.Failed(logger, UseCase<TMessage>.Module, UseCase<TMessage>.Name, elapsedMs, exception.GetType().Name);
        }
    }
}
