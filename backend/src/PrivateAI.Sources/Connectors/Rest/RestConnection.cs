using PrivateAI.SharedKernel.Chat;
using PrivateAI.SharedKernel.Tools;
using PrivateAI.Sources.Snapshots;

namespace PrivateAI.Sources.Connectors.Rest;

/// <summary>
/// The connection to one system with a REST API: its rows, fetched at most once a day (<see cref="SnapshotCache"/>). A
/// hiccup is hidden by asking again; when the system stays down the last rows are used, and without any it is left alone
/// for a while (<see cref="ConnectorFailurePolicy"/>). Keep one instance per system for the application.
/// </summary>
internal sealed class RestConnection(
    RestConnectorDefinition definition, IRestRowFeed feed, SnapshotCache cache, IConnectorCallLog calls, TimeProvider clock)
    : IConnectorConnection
{
    private readonly Lock _changing = new();

    private readonly IReadOnlyList<ConnectorToolStatus> _tools =
    [
        .. RestToolbox.ToolsOf(definition).Select(tool => new ConnectorToolStatus(
            tool.Name, tool.Description, tool.Parameters, Active: true, Reason: null, Sha256: null, PinnedSha256: null)),
    ];

    // Replaced as a whole, so readers never see half of a change.
    private State _state = new(HasAnswered: false, FailedFetches: 0, PausedUntil: null, Failure: null);

    public string Id => definition.Id;

    /// <summary>
    /// Connected when the system gave its rows the last time it was asked. Its tools are the file's, so they are always
    /// offered.
    /// </summary>
    public ConnectorStatus Status
    {
        get
        {
            var state = Volatile.Read(ref _state);
            return new ConnectorStatus(definition.Id, definition.Source.Label, definition.Type, state.HasAnswered, _tools, state.Failure);
        }
    }

    /// <summary>Fetches the day's rows, so the first question finds them.</summary>
    public async Task ConnectAsync(CancellationToken cancellationToken)
    {
        try
        {
            await RowsAsync(definition.Catalog.Data, cancellationToken);
        }
        catch (RemoteToolServerException)
        {
            // Logged by the feed, and kept for the status.
        }
    }

    /// <summary>The tools, also while the system is down: they then answer from the last rows, or say that there are none.</summary>
    public Task<IChatToolbox?> ToolboxAsync(IReadOnlyCollection<SourceId> offered, CancellationToken cancellationToken) =>
        Task.FromResult<IChatToolbox?>(new RestToolbox(definition, this, offered, clock));

    /// <summary>Today's rows of a list the file names, or the last ones the system gave.</summary>
    /// <exception cref="RemoteToolServerException">The system cannot be asked, and there are no earlier rows.</exception>
    public Task<Snapshot<RestRow>> RowsAsync(string data, CancellationToken cancellationToken) =>
        cache.GetAsync($"{definition.Id}/{data}", limited => FetchAsync(data, limited), cancellationToken);

    private async Task<IReadOnlyList<RestRow>> FetchAsync(string data, CancellationToken cancellationToken)
    {
        if (Volatile.Read(ref _state) is { Failure: { } last } state && clock.GetUtcNow() < state.PausedUntil)
        {
            throw new RemoteToolServerException(last.Error, "The system keeps failing and is left alone for a while.", last);
        }

        for (var attempt = 0; ; attempt++)
        {
            try
            {
                var fetched = await calls.MakeAsync(
                    new ConnectorCall(definition.Id, definition.Type, data) { Attempt = attempt + 1 },
                    clock,
                    () => feed.FetchAllAsync(definition, definition.Data[data], cancellationToken),
                    (call, answer) => call with { RowCount = answer.Rows.Count, PageCount = answer.PageCount });
                Change(_ => new State(HasAnswered: true, FailedFetches: 0, PausedUntil: null, Failure: null));
                return fetched.Rows;
            }
            catch (RemoteToolServerException exception)
            {
                // Why is logged by the feed.
                if (attempt == definition.FailurePolicy.Retries || !ConnectorFailurePolicy.IsWorthRepeating(exception.Error))
                {
                    Change(before => Failed(before, exception));
                    throw;
                }
            }
        }
    }

    // The failures are not set back by the pause: after it, one more is enough for the next.
    private State Failed(State before, RemoteToolServerException failure) => new(
        HasAnswered: false,
        before.FailedFetches + 1,
        before.FailedFetches + 1 >= definition.FailurePolicy.FailuresBeforePause ? clock.GetUtcNow() + definition.FailurePolicy.Pause : null,
        failure);

    private void Change(Func<State, State> change)
    {
        lock (_changing)
        {
            Volatile.Write(ref _state, change(_state));
        }
    }

    /// <param name="FailedFetches">In a row, each with its repeats.</param>
    /// <param name="PausedUntil">Until when the system is left alone.</param>
    private sealed record State(bool HasAnswered, int FailedFetches, DateTimeOffset? PausedUntil, RemoteToolServerException? Failure);
}
