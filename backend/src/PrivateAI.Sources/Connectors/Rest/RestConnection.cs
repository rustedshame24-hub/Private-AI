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

    /// <summary>Fetches the day's rows, of the current month where they are asked for by month, so the first question finds them.</summary>
    public async Task ConnectAsync(CancellationToken cancellationToken)
    {
        try
        {
            var data = definition.Catalog.Data;
            var today = DateOnly.FromDateTime(clock.GetLocalNow().DateTime);
            await (definition.Data[data].Period is null
                ? RowsAsync(data, cancellationToken)
                : MonthAsync(data, new DateOnly(today.Year, today.Month, 1), cancellationToken));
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
        cache.GetAsync($"{definition.Id}/{data}", limited => FetchAsync(data, month: null, limited), cancellationToken);

    /// <summary>Today's rows of one month of a list that is asked for by period, or the last ones the system gave.</summary>
    /// <param name="month">Its first day.</param>
    /// <exception cref="RemoteToolServerException">The system cannot be asked, and there are no earlier rows.</exception>
    public Task<Snapshot<RestRow>> MonthAsync(string data, DateOnly month, CancellationToken cancellationToken) =>
        cache.GetAsync($"{definition.Id}/{data}/{RestFields.Month(month)}", limited => FetchAsync(data, month, limited), cancellationToken);

    public static DateOnly LastDay(DateOnly month) => month.AddMonths(1).AddDays(-1);

    private async Task<IReadOnlyList<RestRow>> FetchAsync(string data, DateOnly? month, CancellationToken cancellationToken)
    {
        var atStart = Volatile.Read(ref _state);
        if (atStart.Failure is { } last && clock.GetUtcNow() < atStart.PausedUntil)
        {
            throw new RemoteToolServerException(last.Error, "The system keeps failing and is left alone for a while.", last);
        }

        (DateOnly First, DateOnly Last)? period = month is { } first ? (first, LastDay(first)) : null;

        for (var attempt = 0; ; attempt++)
        {
            try
            {
                var fetched = await calls.MakeAsync(
                    new ConnectorCall(definition.Id, definition.Type, data) { Attempt = attempt + 1, Period = period },
                    clock,
                    () => feed.FetchAllAsync(definition, definition.Data[data], period, cancellationToken),
                    (call, answer) => call with { RowCount = answer.Rows.Count, PageCount = answer.PageCount });
                Change(_ => new State(HasAnswered: true, FailedFetches: 0, PausedUntil: null, Failure: null));
                return fetched.Rows;
            }
            catch (RemoteToolServerException exception)
            {
                // Why is logged by the feed.
                if (attempt == definition.FailurePolicy.Retries || !ConnectorFailurePolicy.IsWorthRepeating(exception.Error))
                {
                    Change(now => Failed(now, atStart, exception));
                    throw;
                }
            }
        }
    }

    /// <summary>
    /// The failures are not set back by the pause: after it, one more is enough for the next. The months of one question are
    /// fetched together, so those that fail together are counted once.
    /// </summary>
    private State Failed(State now, State atStart, RemoteToolServerException failure)
    {
        var failed = Math.Max(now.FailedFetches, atStart.FailedFetches + 1);
        return new State(
            HasAnswered: false,
            failed,
            failed >= definition.FailurePolicy.FailuresBeforePause ? clock.GetUtcNow() + definition.FailurePolicy.Pause : null,
            failure);
    }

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
