using PrivateAI.SharedKernel.Diagnostics;

namespace PrivateAI.Infrastructure.Persistence.Logs;

/// <summary>A row of one of the log tables. Codes, names, numbers and dates only: never a value of a question or an answer.</summary>
public abstract class LogEntry
{
    /// <summary>Given by the database, in the order the rows are saved.</summary>
    public long Id { get; private set; }

    /// <summary>When what it is about ended.</summary>
    public required DateTimeOffset CreatedAt { get; init; }

    /// <summary>The question it belongs to (<see cref="CurrentTrace"/>).</summary>
    public string? TraceId { get; init; } = CurrentTrace.Id;
}

/// <summary>One tool call: a row of <c>logs.tool_runs</c>.</summary>
public sealed class ToolRunEntry : LogEntry
{
    public required Guid TenantId { get; init; }

    public required Guid OwnerId { get; init; }

    public required string Source { get; init; }

    /// <summary>Null for a tool the model made up.</summary>
    public string? Tool { get; init; }

    public string? ToolVersion { get; init; }

    /// <summary>The version the customer's folder gives itself.</summary>
    public required string ConfigurationVersion { get; init; }

    public required string Outcome { get; init; }

    public required long DurationMs { get; init; }

    public required int RecordCount { get; init; }

    public int? RowsRead { get; init; }

    public DateOnly? DataAsOf { get; init; }

    public DateOnly? PeriodFrom { get; init; }

    public DateOnly? PeriodTo { get; init; }

    /// <summary>The names of the arguments it ran with.</summary>
    public required string[] Arguments { get; init; }

    /// <summary>The names of the arguments that were left out because the question does not mention them.</summary>
    public required string[] LeftOut { get; init; }

    /// <summary>Each as its code and the names it is about, such as "ReadAsOtherField:rak>barang".</summary>
    public required string[] Decisions { get; init; }
}

/// <summary>One call to a customer's system: a row of <c>logs.connector_calls</c>.</summary>
public sealed class ConnectorCallEntry : LogEntry
{
    public required string Connector { get; init; }

    public required string Type { get; init; }

    public required string Operation { get; init; }

    public DateOnly? PeriodFrom { get; init; }

    public DateOnly? PeriodTo { get; init; }

    public required string Outcome { get; init; }

    public int? HttpStatus { get; init; }

    public required long DurationMs { get; init; }

    public int? RowCount { get; init; }

    public int? PageCount { get; init; }

    public required int Attempt { get; init; }
}
