using PrivateAI.SharedKernel.Chat;
using PrivateAI.SharedKernel.Tools;

namespace PrivateAI.Sources.Connectors;

/// <summary>
/// The connection to one system that speaks MCP: made on first use, made again after a failure, and left alone while the system keeps
/// failing (<see cref="ConnectorFailurePolicy"/>). Every new connection lists the tools and reviews them again, so a
/// definition that changed meanwhile is noticed.
/// </summary>
internal sealed class ConnectorConnection(
    McpConnectorDefinition definition, IRemoteToolServerFactory servers, IConnectorCallLog calls, TimeProvider clock)
    : IConnectorConnection, IRemoteToolCaller, IAsyncDisposable
{
    // How the log names asking which tools there are.
    private const string ListOperation = "tools/list";

    // One connection attempt at a time.
    private readonly SemaphoreSlim _connecting = new(1, 1);

    // Replaced as a whole, so readers never see half of a change.
    private State _state = new(Server: null, Toolbox: null, ConnectorToolReview.NotReached(definition), PausedUntil: null, Failure: null);

    private int _failedCalls;

    public string Id => definition.Id;

    public ConnectorStatus Status
    {
        get
        {
            var state = Volatile.Read(ref _state);
            return new ConnectorStatus(
                definition.Id, definition.Source.Label, definition.Type, state.Server is not null, state.Tools, state.Failure);
        }
    }

    public async Task ConnectAsync(CancellationToken cancellationToken) =>
        await ConnectedAsync(definition.FailurePolicy.Retries, cancellationToken);

    /// <summary>The system's tools; <c>null</c> when it cannot be used right now, or none of its tools is offered.</summary>
    public async Task<IChatToolbox?> ToolboxAsync(IReadOnlyCollection<SourceId> offered, CancellationToken cancellationToken) =>
        (await ConnectedAsync(definition.FailurePolicy.Retries, cancellationToken)).Toolbox;

    /// <remarks>A call may be repeated because only tools that read data are offered.</remarks>
    public async Task<RemoteToolResult> CallAsync(
        string name, IReadOnlyDictionary<string, object?> arguments, CancellationToken cancellationToken)
    {
        for (var attempt = 0; ; attempt++)
        {
            var server = await ServerOfferingAsync(name, cancellationToken);
            try
            {
                var result = await calls.MakeAsync(
                    new ConnectorCall(definition.Id, definition.Type, name) { Attempt = attempt + 1 },
                    clock,
                    () => server.CallAsync(name, arguments, cancellationToken),
                    (call, answer) => answer.IsError ? call with { Outcome = ConnectorCallOutcome.Refused } : call);
                Volatile.Write(ref _failedCalls, 0);
                return result;
            }
            catch (RemoteToolServerException exception)
            {
                var isLast = attempt == definition.FailurePolicy.Retries || !ConnectorFailurePolicy.IsWorthRepeating(exception.Error);

                // Not set back by the pause: after it, one more failure is enough for the next.
                var pause = isLast && Interlocked.Increment(ref _failedCalls) >= definition.FailurePolicy.FailuresBeforePause;
                await DisconnectAsync(server, exception, pause);
                if (isLast)
                {
                    throw;
                }
            }
        }
    }

    public async ValueTask DisposeAsync()
    {
        if (_state.Server is { } server)
        {
            await server.DisposeAsync();
        }

        _connecting.Dispose();
    }

    /// <summary>The connection to call a tool on, made again after a failure.</summary>
    /// <exception cref="RemoteToolServerException">
    /// The system is left alone, could not be connected, or no longer offers the tool as it was pinned.
    /// </exception>
    private async Task<IRemoteToolServer> ServerOfferingAsync(string tool, CancellationToken cancellationToken)
    {
        var state = await ConnectedAsync(retries: 0, cancellationToken);
        if (state.Server is null)
        {
            throw new RemoteToolServerException(RemoteToolServerError.Unreachable, "The system is not connected.");
        }

        return state.Toolbox?.Tools.Any(offered => offered.Name == tool) == true
            ? state.Server
            : throw new RemoteToolServerException(RemoteToolServerError.Failed, "The system no longer offers this tool as it was pinned.");
    }

    /// <summary>The state after connecting, if that was needed and the system is not left alone.</summary>
    private async Task<State> ConnectedAsync(int retries, CancellationToken cancellationToken)
    {
        await _connecting.WaitAsync(cancellationToken);
        try
        {
            if (_state.Server is null && !(clock.GetUtcNow() < _state.PausedUntil))
            {
                Volatile.Write(ref _state, await ConnectAsync(retries, cancellationToken));
            }

            return _state;
        }
        finally
        {
            _connecting.Release();
        }
    }

    private async Task<State> ConnectAsync(int retries, CancellationToken cancellationToken)
    {
        for (var attempt = 0; ; attempt++)
        {
            var server = servers.Create(definition);
            try
            {
                var offered = await calls.MakeAsync(
                    new ConnectorCall(definition.Id, definition.Type, ListOperation) { Attempt = attempt + 1 },
                    clock,
                    () => server.ListToolsAsync(cancellationToken),
                    (call, _) => call);
                var (active, statuses) = ConnectorToolReview.Review(definition, offered);
                return new State(
                    server, active.Count > 0 ? new ConnectorToolbox(definition, active, this) : null, statuses, PausedUntil: null, Failure: null);
            }
            catch (Exception exception) when (exception is RemoteToolServerException or OperationCanceledException)
            {
                await server.DisposeAsync();
                if (exception is not RemoteToolServerException failure)
                {
                    throw;
                }

                // Why is logged by the server.
                if (attempt == retries || !ConnectorFailurePolicy.IsWorthRepeating(failure.Error))
                {
                    return _state with { PausedUntil = clock.GetUtcNow() + definition.FailurePolicy.Pause, Failure = failure };
                }
            }
        }
    }

    /// <summary>
    /// Gives up a connection that failed, unless another request already did: then the state is of a newer connection.
    /// </summary>
    private async Task DisconnectAsync(IRemoteToolServer failed, RemoteToolServerException failure, bool pause)
    {
        var state = Volatile.Read(ref _state);
        var without = state with
        {
            Server = null,
            Toolbox = null,
            PausedUntil = pause ? clock.GetUtcNow() + definition.FailurePolicy.Pause : null,
            Failure = failure,
        };
        if (state.Server == failed && Interlocked.CompareExchange(ref _state, without, state) == state)
        {
            await failed.DisposeAsync();
        }
    }

    /// <param name="Server">The open connection; <c>null</c> when there is none.</param>
    /// <param name="Toolbox">The tools offered on it; <c>null</c> when there are none.</param>
    /// <param name="Tools">Every tool with whether it is offered, as last seen.</param>
    /// <param name="PausedUntil">Until when the system is left alone.</param>
    /// <param name="Failure">What ended the last connection, or kept it from being made.</param>
    private sealed record State(
        IRemoteToolServer? Server,
        ConnectorToolbox? Toolbox,
        IReadOnlyList<ConnectorToolStatus> Tools,
        DateTimeOffset? PausedUntil,
        RemoteToolServerException? Failure);
}
