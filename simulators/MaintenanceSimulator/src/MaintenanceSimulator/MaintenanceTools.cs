using System.ComponentModel;
using ModelContextProtocol.Server;

namespace MaintenanceSimulator;

/// <summary>
/// The vendor's MCP tools. Described for any customer, not for Private AI: in English, with no examples in Indonesian.
/// Parameter names are the vendor's wire names (group_by, below_minimum). A refused request throws
/// <see cref="MaintenanceQueryException"/>, which <see cref="RefusedToolCalls"/> turns into a tool error.
/// </summary>
[McpServerToolType]
internal sealed class MaintenanceTools
{
    private const string DateHint = "A date written as yyyy-MM-dd.";
    private const string AssetHint = "Machine code, for example M-03.";

    [McpServerTool(Name = "list_assets", ReadOnly = true, UseStructuredContent = true)]
    [Description("Lists the plant's machines (assets) with their production line, location and status.")]
    public static Rows<Asset> ListAssets(
        [Description("Production line, for example \"Lini A\".")] string? line = null,
        [Description("One of: running, down, maintenance.")] string? status = null) =>
        new Rows<Asset>(MaintenanceQueries.ListAssets(line, status));

    [McpServerTool(Name = "list_work_orders", ReadOnly = true, UseStructuredContent = true)]
    [Description("Lists work orders, optionally filtered. 'from' and 'to' are the days the work orders were opened.")]
    public static Rows<WorkOrderRow> ListWorkOrders(
        [Description(AssetHint)] string? asset = null,
        [Description("One of: breakdown, preventive, corrective.")] string? type = null,
        [Description("One of: open, in_progress, waiting_parts, done.")] string? status = null,
        [Description("One of: high, medium, low.")] string? priority = null,
        [Description(DateHint)] string? from = null,
        [Description(DateHint)] string? to = null) =>
        new Rows<WorkOrderRow>(MaintenanceQueries.ListWorkOrders(asset, type, status, priority, from, to));

    [McpServerTool(Name = "get_work_order", ReadOnly = true, UseStructuredContent = true)]
    [Description("Returns one work order with its symptom, cause and the action taken.")]
    public static WorkOrder GetWorkOrder([Description("Work order number, for example WO-2026-0142.")] string number) =>
        MaintenanceQueries.GetWorkOrder(number);

    [McpServerTool(Name = "work_order_summary", ReadOnly = true, UseStructuredContent = true)]
    [Description("Counts work orders per group. 'from' and 'to' are the days the work orders were opened.")]
    public static Rows<CountRow> WorkOrderSummary(
        [Description("One of: status, type, priority, asset, line, technician, month.")] string group_by,
        [Description(DateHint)] string? from = null,
        [Description(DateHint)] string? to = null,
        [Description("Only this type: breakdown, preventive or corrective.")] string? type = null,
        [Description("Only this status: open, in_progress, waiting_parts or done.")] string? status = null) =>
        new Rows<CountRow>(MaintenanceQueries.WorkOrderSummary(group_by, from, to, type, status));

    [McpServerTool(Name = "downtime_summary", ReadOnly = true, UseStructuredContent = true)]
    [Description("Adds up breakdown downtime per group: number of breakdowns, total downtime in minutes and the average minutes per breakdown.")]
    public static Rows<DowntimeRow> DowntimeSummary(
        [Description("One of: asset, line, technician, month.")] string group_by,
        [Description(DateHint)] string? from = null,
        [Description(DateHint)] string? to = null) =>
        new Rows<DowntimeRow>(MaintenanceQueries.DowntimeSummary(group_by, from, to));

    [McpServerTool(Name = "list_maintenance_schedule", ReadOnly = true, UseStructuredContent = true)]
    [Description("Lists planned maintenance tasks with the day each was last done and is next due. 'from' and 'to' are due dates.")]
    public static Rows<ScheduledTask> ListMaintenanceSchedule(
        [Description(AssetHint)] string? asset = null,
        [Description(DateHint)] string? from = null,
        [Description(DateHint)] string? to = null,
        [Description("true to list only tasks that are past their due date.")] bool? overdue = null) =>
        new Rows<ScheduledTask>(MaintenanceQueries.ListSchedule(asset, from, to, overdue));

    [McpServerTool(Name = "list_spare_parts", ReadOnly = true, UseStructuredContent = true)]
    [Description("Lists spare parts with their stock, minimum stock, rack and the machine that uses them.")]
    public static Rows<SparePart> ListSpareParts(
        [Description(AssetHint)] string? asset = null,
        [Description("true to list only parts whose stock is below the minimum.")] bool? below_minimum = null) =>
        new Rows<SparePart>(MaintenanceQueries.ListSpareParts(asset, below_minimum));
}
