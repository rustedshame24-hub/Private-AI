using System.Diagnostics;
using Mediator;
using PrivateAI.SharedKernel.Messaging;

namespace PrivateAI.API.Pipeline;

/// <summary>
/// Logs every command and query once, when it ends. Outermost in the pipeline, so refused input is logged too. An
/// exception is passed on unchanged; its details are logged by whoever handles it.
/// </summary>
internal sealed class LoggingBehavior<TMessage, TResponse>(ILogger<LoggingBehavior<TMessage, TResponse>> logger)
    : IPipelineBehavior<TMessage, TResponse>
    where TMessage : notnull, IMessage
{
    public async ValueTask<TResponse> Handle(
        TMessage message, MessageHandlerDelegate<TMessage, TResponse> next, CancellationToken cancellationToken)
    {
        var timer = Stopwatch.StartNew();
        TResponse response;
        try
        {
            response = await next(message, cancellationToken);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            UseCaseLog.Cancelled(logger, UseCase<TMessage>.Module, UseCase<TMessage>.Name, timer.ElapsedMilliseconds);
            throw;
        }
        catch (Exception exception)
        {
            UseCaseLog.Failed(
                logger, UseCase<TMessage>.Module, UseCase<TMessage>.Name, timer.ElapsedMilliseconds, exception.GetType().Name);
            throw;
        }

        if (response is IValidated { Invalid: { } invalid })
        {
            UseCaseLog.Refused(logger, UseCase<TMessage>.Module, UseCase<TMessage>.Name, timer.ElapsedMilliseconds, invalid.Field);
        }
        else
        {
            UseCaseLog.Finished(
                logger, UseCase<TMessage>.Level, UseCase<TMessage>.Module, UseCase<TMessage>.Name, timer.ElapsedMilliseconds);
        }

        return response;
    }
}
