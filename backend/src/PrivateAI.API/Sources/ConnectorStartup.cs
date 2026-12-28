using PrivateAI.SharedKernel.Diagnostics;
using PrivateAI.Sources.Connectors;

namespace PrivateAI.API.Sources;

/// <summary>
/// Reaches every connector once at the start and writes its state to the log: which tools are offered and, for the
/// others, why not and the fingerprint to pin. A system that is down does not stop the API; it is tried again later.
/// </summary>
internal sealed partial class ConnectorStartup(ConnectorRegistry registry, ILogger<ConnectorStartup> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var trace = CurrentTrace.Begin("connect at the start");
        try
        {
            await registry.ConnectAllAsync(stoppingToken);
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
        {
            return;
        }

        foreach (var connector in registry.Statuses)
        {
            Log(connector);
        }
    }

    private void Log(ConnectorStatus connector)
    {
        if (!connector.Connected)
        {
            LogNotConnected(logger, connector.Id, connector.Label);
            return;
        }

        LogConnected(logger, connector.Id, connector.Label, connector.Tools.Count(tool => tool.Active), connector.Tools.Count);
        foreach (var tool in connector.Tools.Where(tool => !tool.Active))
        {
            LogToolNotOffered(logger, connector.Id, tool.Name, tool.Reason, tool.Sha256 ?? "-");
        }
    }

    [LoggerMessage(EventId = 1, Level = LogLevel.Information, Message = "Connector {ConnectorId} ({Label}): connected, {Offered} of {Tools} tools offered")]
    private static partial void LogConnected(ILogger logger, string connectorId, string label, int offered, int tools);

    [LoggerMessage(EventId = 2, Level = LogLevel.Warning,
        Message = "Connector {ConnectorId} ({Label}): not connected; its questions are answered with \"cannot be reached\" until it is")]
    private static partial void LogNotConnected(ILogger logger, string connectorId, string label);

    [LoggerMessage(EventId = 3, Level = LogLevel.Warning, Message = "Connector {ConnectorId}: tool {Tool} is not offered. {Reason} sha256 {Sha256}")]
    private static partial void LogToolNotOffered(ILogger logger, string connectorId, string tool, string? reason, string sha256);
}
