using PrivateAI.Chat.Application;
using PrivateAI.SharedKernel.Identity;
using PrivateAI.Sources.Connectors;

namespace PrivateAI.Infrastructure.Persistence.Logs;

/// <summary>Puts every tool call in line for <c>logs.tool_runs</c>.</summary>
/// <param name="configurationVersion">The version the customer's folder gives itself.</param>
internal sealed class StoredToolRunLog(LogBuffer waiting, ICurrentUser user, string configurationVersion, TimeProvider clock) : IToolRunLog
{
    public void Write(ToolRun run)
    {
        ArgumentNullException.ThrowIfNull(run);

        waiting.Add(new ToolRunEntry
        {
            CreatedAt = clock.GetUtcNow(),
            TenantId = user.TenantId.Value,
            OwnerId = user.UserId.Value,
            Source = run.Source.Value,
            Tool = run.Tool?.Tool.Name,
            ToolVersion = run.Tool?.Version,
            ConfigurationVersion = configurationVersion,
            Outcome = run.Outcome.ToString(),
            DurationMs = (long)run.Duration.TotalMilliseconds,
            RecordCount = run.RecordCount,
            RowsRead = run.Details.RowsRead,
            DataAsOf = run.Details.DataAsOf,
            PeriodFrom = run.Details.PeriodFrom,
            PeriodTo = run.Details.PeriodTo,
            Arguments = [.. run.Arguments],
            LeftOut = [.. run.LeftOut],
            Decisions = [.. run.Details.Decisions.Select(decision => decision.ToString())],
        });
    }
}

/// <summary>Puts every call to a customer's system in line for <c>logs.connector_calls</c>.</summary>
internal sealed class StoredConnectorCallLog(LogBuffer waiting, TimeProvider clock) : IConnectorCallLog
{
    public void Write(ConnectorCall made)
    {
        ArgumentNullException.ThrowIfNull(made);

        waiting.Add(new ConnectorCallEntry
        {
            CreatedAt = clock.GetUtcNow(),
            Connector = made.ConnectorId,
            Type = made.Type,
            Operation = made.Operation,
            PeriodFrom = made.Period?.First,
            PeriodTo = made.Period?.Last,
            Outcome = made.Outcome.ToString(),
            HttpStatus = made.HttpStatus,
            DurationMs = (long)made.Duration.TotalMilliseconds,
            RowCount = made.RowCount,
            PageCount = made.PageCount,
            Attempt = made.Attempt,
        });
    }
}
