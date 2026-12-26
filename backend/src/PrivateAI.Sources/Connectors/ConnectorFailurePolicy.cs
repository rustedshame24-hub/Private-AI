namespace PrivateAI.Sources.Connectors;

/// <summary>
/// What happens when a system cannot be asked. A hiccup is hidden by asking again; a system that keeps failing is left
/// alone for a while, so its questions are answered at once instead of each waiting for it.
/// </summary>
/// <param name="Retries">How often a request is repeated on a new connection.</param>
/// <param name="FailuresBeforePause">Failed calls in a row after which the system is left alone.</param>
/// <param name="Pause">How long it is left alone, also after it could not be connected at all.</param>
public sealed record ConnectorFailurePolicy(int Retries, int FailuresBeforePause, TimeSpan Pause)
{
    public static readonly ConnectorFailurePolicy Default = new(Retries: 1, FailuresBeforePause: 3, Pause: TimeSpan.FromSeconds(30));

    /// <summary>
    /// Asking again only helps when the connection failed. After a timeout the user would wait twice as long, and a
    /// refused token stays refused.
    /// </summary>
    internal static bool IsWorthRepeating(RemoteToolServerError error) =>
        error is RemoteToolServerError.Unreachable or RemoteToolServerError.Failed;
}
