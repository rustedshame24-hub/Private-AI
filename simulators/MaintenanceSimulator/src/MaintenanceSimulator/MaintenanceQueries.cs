using System.Globalization;

namespace MaintenanceSimulator;

/// <summary>A request the system refuses, with a message a caller can act on: the valid values are named.</summary>
internal sealed class MaintenanceQueryException(string message) : Exception(message);

/// <summary>Every question the system answers, for the MCP tools and the REST endpoints alike.</summary>
internal static class MaintenanceQueries
{
    private const string DateFormat = "yyyy-MM-dd";

    private static readonly string[] AssetStatuses = ["running", "down", "maintenance"];
    private static readonly string[] Types = ["breakdown", "preventive", "corrective"];
    private static readonly string[] Statuses = ["open", "in_progress", "waiting_parts", "done"];
    private static readonly string[] Priorities = ["high", "medium", "low"];

    public static IReadOnlyList<Asset> ListAssets(string? line, string? status)
    {
        var wantedLine = Line(line);
        var wantedStatus = OneOf(status, "status", AssetStatuses);
        return [.. MaintenanceData.Assets
            .Where(asset => wantedLine is null || asset.Line == wantedLine)
            .Where(asset => wantedStatus is null || asset.Status == wantedStatus)];
    }

    public static IReadOnlyList<WorkOrderRow> ListWorkOrders(
        string? asset, string? type, string? status, string? priority, string? from, string? to) =>
        [.. Filter(asset, type, status, priority, from, to).Select(order => order.ToRow())];

    public static WorkOrder GetWorkOrder(string? number)
    {
        var wanted = Required(number, "number");
        return MaintenanceData.WorkOrders.FirstOrDefault(order => order.Number.Equals(wanted, StringComparison.OrdinalIgnoreCase))
            ?? throw new MaintenanceQueryException($"There is no work order '{wanted}'. Numbers look like WO-2026-0142.");
    }

    public static IReadOnlyList<ScheduledTask> ListSchedule(string? asset, string? from, string? to, bool? overdue)
    {
        var wantedAsset = AssetCode(asset);
        var (first, last) = (Date(from, "from"), Date(to, "to"));
        return [.. MaintenanceData.Schedule
            .Where(task => wantedAsset is null || task.Asset == wantedAsset)
            .Where(task => first is null || task.NextDue >= first)
            .Where(task => last is null || task.NextDue <= last)
            .Where(task => overdue != true || task.Status == "overdue")
            .OrderBy(task => task.NextDue)
            .ThenBy(task => task.Asset, StringComparer.Ordinal)];
    }

    public static IReadOnlyList<SparePart> ListSpareParts(string? asset, bool? belowMinimum)
    {
        var wantedAsset = AssetCode(asset);
        return [.. MaintenanceData.SpareParts
            .Where(part => wantedAsset is null || part.UsedBy == wantedAsset)
            .Where(part => belowMinimum != true || part.Stock < part.Minimum)];
    }

    /// <summary>The work orders a list or a summary is about, by the day they were opened.</summary>
    internal static IEnumerable<WorkOrder> Filter(string? asset, string? type, string? status, string? priority, string? from, string? to)
    {
        var wantedAsset = AssetCode(asset);
        var wantedType = OneOf(type, "type", Types);
        var wantedStatus = OneOf(status, "status", Statuses);
        var wantedPriority = OneOf(priority, "priority", Priorities);
        var (first, last) = (Date(from, "from"), Date(to, "to"));
        return MaintenanceData.WorkOrders
            .Where(order => wantedAsset is null || order.Asset == wantedAsset)
            .Where(order => wantedType is null || order.Type == wantedType)
            .Where(order => wantedStatus is null || order.Status == wantedStatus)
            .Where(order => wantedPriority is null || order.Priority == wantedPriority)
            .Where(order => first is null || order.Opened >= first)
            .Where(order => last is null || order.Opened <= last);
    }

    internal static string Required(string? value, string name) =>
        string.IsNullOrWhiteSpace(value) ? throw new MaintenanceQueryException($"'{name}' is required.") : value.Trim();

    /// <summary>The allowed value the caller meant, whatever its letter case; <c>null</c> when none was given.</summary>
    internal static string? OneOf(string? value, string name, IReadOnlyList<string> allowed)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return null;
        }

        var wanted = value.Trim();
        return allowed.FirstOrDefault(candidate => candidate.Equals(wanted, StringComparison.OrdinalIgnoreCase))
            ?? throw new MaintenanceQueryException($"Unknown {name} '{wanted}'. Use one of: {string.Join(", ", allowed)}.");
    }

    private static string? AssetCode(string? value) =>
        OneOf(value, "asset", [.. MaintenanceData.Assets.Select(asset => asset.Code)]);

    private static string? Line(string? value) =>
        OneOf(value, "line", [.. MaintenanceData.Assets.Select(asset => asset.Line).Distinct()]);

    private static DateOnly? Date(string? value, string name)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return null;
        }

        return DateOnly.TryParseExact(value.Trim(), DateFormat, CultureInfo.InvariantCulture, DateTimeStyles.None, out var date)
            ? date
            : throw new MaintenanceQueryException($"'{name}' must be a date written as {DateFormat}, for example 2026-12-31.");
    }
}
