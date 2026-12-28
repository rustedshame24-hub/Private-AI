namespace PrivateAI.Sources.Connectors;

/// <summary>How a call to a customer's system ended.</summary>
public enum ConnectorCallOutcome
{
    Answered,

    /// <summary>The system answered that it does not do what it was asked.</summary>
    Refused,

    Unreachable,

    /// <summary>The system refused the key.</summary>
    Unauthorized,

    TimedOut,

    /// <summary>The system answered in a way that could not be used, or something unexpected went wrong.</summary>
    Failed,

    /// <summary>The question was cancelled.</summary>
    Stopped,
}

/// <summary>One call to a customer's system, for the log. What was asked and what it answered are not in it: both hold personal data.</summary>
/// <param name="ConnectorId">The connector's id.</param>
/// <param name="Type">How the system is reached: "rest" or "mcp".</param>
/// <param name="Operation">The list in the connector file, or the tool's name.</param>
public sealed record ConnectorCall(string ConnectorId, string Type, string Operation)
{
    /// <summary>1 for the first time, more when it is asked again after a failure.</summary>
    public int Attempt { get; init; } = 1;

    public ConnectorCallOutcome Outcome { get; init; }

    public TimeSpan Duration { get; init; }

    /// <summary>What the system refused with; <c>null</c> when it answered, or was not reached.</summary>
    public int? HttpStatus { get; init; }

    /// <summary>How many rows it gave; <c>null</c> when that is not known.</summary>
    public int? RowCount { get; init; }

    public int? PageCount { get; init; }

    /// <summary>The days asked for; <c>null</c> when the call is not about a period.</summary>
    public (DateOnly First, DateOnly Last)? Period { get; init; }
}

/// <summary>Where every call to a customer's system is written down.</summary>
public interface IConnectorCallLog
{
    void Write(ConnectorCall made);
}

internal static class ConnectorCalls
{
    /// <summary>Makes the call and writes down how it ended, whatever happens.</summary>
    /// <param name="answered">Adds what the log is told about the answer.</param>
    public static async Task<T> MakeAsync<T>(
        this IConnectorCallLog log, ConnectorCall call, TimeProvider clock, Func<Task<T>> ask, Func<ConnectorCall, T, ConnectorCall> answered)
    {
        var started = clock.GetTimestamp();
        var ended = call with { Outcome = ConnectorCallOutcome.Stopped };
        try
        {
            var answer = await ask();
            ended = answered(call with { Outcome = ConnectorCallOutcome.Answered }, answer);
            return answer;
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            ended = call with { Outcome = OutcomeOf(exception), HttpStatus = (exception as RemoteToolServerException)?.HttpStatus };
            throw;
        }
        finally
        {
            log.Write(ended with { Duration = clock.GetElapsedTime(started) });
        }
    }

    private static ConnectorCallOutcome OutcomeOf(Exception exception) => (exception as RemoteToolServerException)?.Error switch
    {
        RemoteToolServerError.Unreachable => ConnectorCallOutcome.Unreachable,
        RemoteToolServerError.Unauthorized => ConnectorCallOutcome.Unauthorized,
        RemoteToolServerError.TimedOut => ConnectorCallOutcome.TimedOut,
        _ => ConnectorCallOutcome.Failed,
    };
}
