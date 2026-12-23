using System.Text.Json.Serialization;

namespace MaintenanceSimulator;

/// <summary>What a list tool or endpoint returns: <c>{ "rows": [ … ] }</c>.</summary>
internal sealed record Rows<T>([property: JsonPropertyName("rows")] IReadOnlyList<T> Items);

internal sealed record Asset(
    [property: JsonPropertyName("code")] string Code,
    [property: JsonPropertyName("name")] string Name,
    [property: JsonPropertyName("line")] string Line,
    [property: JsonPropertyName("location")] string Location,
    [property: JsonPropertyName("status")] string Status,
    [property: JsonPropertyName("installed_year")] int InstalledYear);

/// <summary>A work order with every detail (<c>get_work_order</c>).</summary>
internal sealed record WorkOrder(
    [property: JsonPropertyName("number")] string Number,
    [property: JsonPropertyName("asset")] string Asset,
    [property: JsonPropertyName("type")] string Type,
    [property: JsonPropertyName("priority")] string Priority,
    [property: JsonPropertyName("status")] string Status,
    [property: JsonPropertyName("opened")] DateOnly Opened,
    [property: JsonPropertyName("closed")] DateOnly? Closed,
    [property: JsonPropertyName("downtime_minutes")] int DowntimeMinutes,
    [property: JsonPropertyName("symptom")] string Symptom,
    [property: JsonPropertyName("cause")] string Cause,
    [property: JsonPropertyName("action")] string Action,
    [property: JsonPropertyName("technician")] string Technician)
{
    /// <summary>The work order as a list shows it: without the long texts.</summary>
    public WorkOrderRow ToRow() => new(Number, Asset, Type, Priority, Status, Opened, Closed, DowntimeMinutes, Symptom, Technician);
}

internal sealed record WorkOrderRow(
    [property: JsonPropertyName("number")] string Number,
    [property: JsonPropertyName("asset")] string Asset,
    [property: JsonPropertyName("type")] string Type,
    [property: JsonPropertyName("priority")] string Priority,
    [property: JsonPropertyName("status")] string Status,
    [property: JsonPropertyName("opened")] DateOnly Opened,
    [property: JsonPropertyName("closed")] DateOnly? Closed,
    [property: JsonPropertyName("downtime_minutes")] int DowntimeMinutes,
    [property: JsonPropertyName("symptom")] string Symptom,
    [property: JsonPropertyName("technician")] string Technician);

internal sealed record SparePart(
    [property: JsonPropertyName("code")] string Code,
    [property: JsonPropertyName("name")] string Name,
    [property: JsonPropertyName("stock")] int Stock,
    [property: JsonPropertyName("minimum")] int Minimum,
    [property: JsonPropertyName("unit")] string Unit,
    [property: JsonPropertyName("rack")] string Rack,
    [property: JsonPropertyName("used_by")] string UsedBy);

internal sealed record ScheduledTask(
    [property: JsonPropertyName("asset")] string Asset,
    [property: JsonPropertyName("task")] string Task,
    [property: JsonPropertyName("interval_days")] int IntervalDays,
    [property: JsonPropertyName("last_done")] DateOnly LastDone,
    [property: JsonPropertyName("next_due")] DateOnly NextDue,
    [property: JsonPropertyName("status")] string Status,
    [property: JsonPropertyName("technician")] string Technician);

internal sealed record CountRow(
    [property: JsonPropertyName("group")] string Group,
    [property: JsonPropertyName("count")] int Count);

internal sealed record DowntimeRow(
    [property: JsonPropertyName("group")] string Group,
    [property: JsonPropertyName("breakdowns")] int Breakdowns,
    [property: JsonPropertyName("downtime_minutes")] int DowntimeMinutes,
    [property: JsonPropertyName("average_minutes")] double AverageMinutes);
