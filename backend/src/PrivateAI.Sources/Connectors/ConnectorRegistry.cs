using PrivateAI.SharedKernel.Tools;

namespace PrivateAI.Sources.Connectors;

/// <summary>
/// The systems registered by connector files. Each is connected on first use (or at the start): its tools are
/// listed once, and only those the file allows, whose definition still has the pinned fingerprint, whose
/// parameters are flat and which the vendor does not mark as changing data, are offered to the model.
/// </summary>
/// <remarks>
/// A system that cannot be reached is not an error of the application: its questions are answered with "cannot be
/// reached", and it is tried again after <see cref="RetryAfter"/>. A system that fails a call is connected again on
/// the next question.
/// </remarks>
public sealed class ConnectorRegistry : IAsyncDisposable
{
    /// <summary>How long a system that could not be reached is left alone, so every question does not wait for it.</summary>
    public static readonly TimeSpan RetryAfter = TimeSpan.FromSeconds(30);

    private const string NotReachedYet = "The system has not been reached yet.";
    private const string MarkedAsChanging = "The system marks it as changing data. Only tools that read data are offered.";

    private readonly IReadOnlyList<Entry> _entries;
    private readonly IRemoteToolServerFactory _servers;
    private readonly TimeProvider _clock;

    public ConnectorRegistry(IReadOnlyList<ConnectorDefinition> definitions, IRemoteToolServerFactory servers, TimeProvider clock)
    {
        ArgumentNullException.ThrowIfNull(definitions);

        _entries = [.. definitions.Select(definition => new Entry(definition, NotConnected(definition)))];
        _servers = servers;
        _clock = clock;
    }

    /// <summary>Every connector as it is now; never the token.</summary>
    public IReadOnlyList<ConnectorStatus> Statuses =>
        [.. _entries.Select(entry => new ConnectorStatus(
            entry.Definition.Id, entry.Definition.Source.Label, entry.Definition.Type, entry.State.Connected, entry.State.Tools))];

    /// <summary>
    /// The tools of a connector; <c>null</c> when the system cannot be used right now (unreachable, or none of its
    /// tools is active) or the id is unknown. Connects when it has not yet.
    /// </summary>
    public async Task<IChatToolbox?> ToolboxAsync(string connectorId, CancellationToken cancellationToken)
    {
        if (_entries.FirstOrDefault(candidate => candidate.Definition.Id == connectorId) is not { } entry)
        {
            return null;
        }

        await entry.Gate.WaitAsync(cancellationToken);
        try
        {
            if (entry.State.Connected)
            {
                return entry.State.Toolbox;
            }

            if (entry.State.FailedAt is { } failedAt && _clock.GetUtcNow() - failedAt < RetryAfter)
            {
                return null;
            }

            await ConnectAsync(entry, cancellationToken);
            return entry.State.Toolbox;
        }
        finally
        {
            entry.Gate.Release();
        }
    }

    /// <summary>Connects every system once, at the start, so its state is known before the first question.</summary>
    public async Task ConnectAllAsync(CancellationToken cancellationToken)
    {
        foreach (var entry in _entries)
        {
            await ToolboxAsync(entry.Definition.Id, cancellationToken);
        }
    }

    public async ValueTask DisposeAsync()
    {
        foreach (var entry in _entries)
        {
            if (entry.Server is not null)
            {
                await entry.Server.DisposeAsync();
            }

            entry.Gate.Dispose();
        }
    }

    private async Task ConnectAsync(Entry entry, CancellationToken cancellationToken)
    {
        if (entry.Server is not null)
        {
            await entry.Server.DisposeAsync();
            entry.Server = null;
        }

        var server = _servers.Create(entry.Definition);
        IReadOnlyList<RemoteTool> offered;
        try
        {
            offered = await server.ListToolsAsync(cancellationToken);
        }
        catch (Exception exception) when (exception is RemoteToolServerException or OperationCanceledException)
        {
            await server.DisposeAsync();
            if (exception is RemoteToolServerException)
            {
                // Why is logged by the server; here the system is only marked as not reached, for a while.
                entry.State = entry.State with { Connected = false, Toolbox = null, FailedAt = _clock.GetUtcNow() };
                return;
            }

            throw;
        }

        var (active, statuses) = Evaluate(entry.Definition, offered);
        entry.Server = server;
        var toolbox = active.Count > 0 ? new ConnectorToolbox(entry.Definition, active, server, () => MarkFailed(entry)) : null;
        entry.State = new State(Connected: true, toolbox, statuses, FailedAt: null);
    }

    /// <summary>A call failed: the next question connects again, at once.</summary>
    private static void MarkFailed(Entry entry) =>
        entry.State = entry.State with { Connected = false, Toolbox = null, FailedAt = null };

    private static (List<ActiveTool> Active, List<ConnectorToolStatus> Statuses) Evaluate(
        ConnectorDefinition definition, IReadOnlyList<RemoteTool> offered)
    {
        var active = new List<ActiveTool>();
        var statuses = new List<ConnectorToolStatus>();
        foreach (var (name, settings) in definition.Tools.OrderBy(tool => tool.Key, StringComparer.Ordinal))
        {
            if (offered.FirstOrDefault(tool => tool.Name == name) is not { } tool)
            {
                statuses.Add(new(name, null, null, Active: false, "The system does not offer this tool.", null, settings.Sha256));
                continue;
            }

            var sha256 = ToolDefinitionHash.Compute(tool);
            var (parameters, unsupported) = ToolParameters.Read(tool.InputSchema);
            var reason = (tool.MarkedEffect, settings.Sha256) switch
            {
                (ToolEffect.ChangesData, _) => MarkedAsChanging,
                (_, null) => "Not pinned yet. Check its description and parameters, then copy its sha256 into the connector file.",
                (_, var pinned) when pinned != sha256 => "Its definition changed since it was pinned. Check it again before pinning the new sha256.",
                _ => unsupported ?? ChartClash(settings, parameters!),
            };
            statuses.Add(new(
                name, tool.Description, parameters?.Select(ToolParameters.ToChatParameter).ToList(), reason is null, reason, sha256, settings.Sha256));
            if (reason is null)
            {
                active.Add(new ActiveTool(tool, parameters!, settings.Chart));
            }
        }

        // Shown so they can be pinned; never offered.
        foreach (var tool in offered.Where(tool => !definition.Tools.ContainsKey(tool.Name)).OrderBy(tool => tool.Name, StringComparer.Ordinal))
        {
            var parameters = ToolParameters.Read(tool.InputSchema).Parameters;
            statuses.Add(new(
                tool.Name,
                tool.Description,
                parameters?.Select(ToolParameters.ToChatParameter).ToList(),
                Active: false,
                tool.MarkedEffect == ToolEffect.ChangesData ? MarkedAsChanging : "Not in the connector file. Add it to 'tools' to use it.",
                ToolDefinitionHash.Compute(tool),
                PinnedSha256: null));
        }

        return (active, statuses);
    }

    // The model asks for a chart with an argument of that name, so the tool's own would be lost.
    private static string? ChartClash(ConnectorToolSettings settings, IReadOnlyList<ConnectorParameter> parameters) =>
        settings.Chart is not null && parameters.Any(parameter => parameter.Name == ConnectorToolbox.ChartArgument)
            ? $"It has its own '{ConnectorToolbox.ChartArgument}' parameter, which clashes with the chart mapping in the connector file."
            : null;

    private static State NotConnected(ConnectorDefinition definition) =>
        new(
            Connected: false,
            Toolbox: null,
            [.. definition.Tools.OrderBy(tool => tool.Key, StringComparer.Ordinal)
                .Select(tool => new ConnectorToolStatus(tool.Key, null, null, Active: false, NotReachedYet, null, tool.Value.Sha256))],
            FailedAt: null);

    /// <summary>One connector's state, replaced as a whole so readers never see half of a change.</summary>
    private sealed record State(bool Connected, ConnectorToolbox? Toolbox, IReadOnlyList<ConnectorToolStatus> Tools, DateTimeOffset? FailedAt);

    private sealed class Entry(ConnectorDefinition definition, State state)
    {
        public ConnectorDefinition Definition { get; } = definition;

        /// <summary>One connection attempt at a time per system.</summary>
        public SemaphoreSlim Gate { get; } = new(1, 1);

        public IRemoteToolServer? Server { get; set; }

        public volatile State State = state;
    }
}
