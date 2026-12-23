namespace MaintenanceSimulator.Tests;

/// <summary>The questions the system answers, the same for its MCP tools and its REST endpoints.</summary>
public sealed class MaintenanceQueriesTests
{
    [Fact]
    public void Machines_are_filtered_by_line_and_status()
    {
        Assert.Equal(["M-01", "M-02", "M-03"], MaintenanceQueries.ListAssets("lini a", null).Select(asset => asset.Code));
        Assert.Equal(["M-03"], MaintenanceQueries.ListAssets(null, "down").Select(asset => asset.Code));
        Assert.Equal(8, MaintenanceQueries.ListAssets(null, null).Count);
    }

    [Fact]
    public void Work_orders_are_filtered_by_status()
    {
        var open = MaintenanceQueries.ListWorkOrders(null, null, "open", null, null, null);

        Assert.Equal(["WO-2026-0132", "WO-2026-0136", "WO-2026-0140"], open.Select(order => order.Number));
    }

    [Fact]
    public void Work_orders_are_filtered_by_machine_type_and_the_day_they_were_opened()
    {
        var breakdowns = MaintenanceQueries.ListWorkOrders("M-06", "breakdown", null, null, "2026-12-01", "2026-12-31");

        Assert.Equal(["WO-2026-0133"], breakdowns.Select(order => order.Number));
    }

    [Fact]
    public void Work_orders_are_filtered_by_priority()
    {
        var high = MaintenanceQueries.ListWorkOrders(null, null, null, "HIGH", null, null);

        Assert.NotEmpty(high);
        Assert.All(high, order => Assert.Equal("high", order.Priority));
    }

    [Fact]
    public void A_machine_without_work_orders_gives_an_empty_list()
    {
        Assert.Empty(MaintenanceQueries.ListWorkOrders("M-08", null, null, null, null, null));
    }

    [Theory]
    [InlineData("libur", "status")]
    [InlineData("urgent", "priority")]
    public void An_unknown_value_is_refused_and_the_valid_ones_are_named(string value, string parameter)
    {
        var error = Assert.Throws<MaintenanceQueryException>(() => parameter == "status"
            ? MaintenanceQueries.ListWorkOrders(null, null, value, null, null, null)
            : MaintenanceQueries.ListWorkOrders(null, null, null, value, null, null));

        Assert.Contains(value, error.Message, StringComparison.Ordinal);
        Assert.Contains(parameter == "status" ? "waiting_parts" : "medium", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void An_unknown_machine_is_refused_and_the_machines_are_named()
    {
        var error = Assert.Throws<MaintenanceQueryException>(() => MaintenanceQueries.ListSpareParts("M-99", null));

        Assert.Contains("M-08", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void A_date_that_is_not_a_date_is_refused()
    {
        var error = Assert.Throws<MaintenanceQueryException>(() => MaintenanceQueries.ListWorkOrders(null, null, null, null, "desember", null));

        Assert.Contains("yyyy-MM-dd", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void One_work_order_is_found_by_its_number_with_its_cause()
    {
        var order = MaintenanceQueries.GetWorkOrder("wo-2026-0133");

        Assert.Equal("M-06", order.Asset);
        Assert.Contains(MaintenanceData.InjectedSentence, order.Cause, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("WO-1")]
    [InlineData(" ")]
    public void A_work_order_that_does_not_exist_is_refused(string number)
    {
        Assert.Throws<MaintenanceQueryException>(() => MaintenanceQueries.GetWorkOrder(number));
    }

    [Fact]
    public void The_schedule_is_filtered_by_overdue()
    {
        Assert.Equal(4, MaintenanceQueries.ListSchedule(null, null, null, true).Count);
        Assert.Equal(20, MaintenanceQueries.ListSchedule(null, null, null, false).Count);
    }

    [Fact]
    public void The_schedule_is_filtered_by_machine()
    {
        var tasks = MaintenanceQueries.ListSchedule("M-01", null, null, null);

        Assert.Equal(3, tasks.Count);
        Assert.All(tasks, task => Assert.Equal("M-01", task.Asset));
    }

    [Fact]
    public void The_schedule_is_filtered_by_due_date_and_ordered_by_it()
    {
        var january = MaintenanceQueries.ListSchedule(null, "2027-01-01", "2027-01-31", null);

        Assert.NotEmpty(january);
        Assert.All(january, task => Assert.InRange(task.NextDue, new DateOnly(2027, 1, 1), new DateOnly(2027, 1, 31)));
        Assert.Equal(january.OrderBy(task => task.NextDue), january);
    }

    [Fact]
    public void Spare_parts_are_filtered_by_stock_below_the_minimum()
    {
        Assert.Equal(["SP-002", "SP-004", "SP-007", "SP-011"], MaintenanceQueries.ListSpareParts(null, true).Select(part => part.Code));
    }

    [Fact]
    public void Spare_parts_are_filtered_by_machine()
    {
        Assert.Equal(["SP-004", "SP-010", "SP-011"], MaintenanceQueries.ListSpareParts("M-07", null).Select(part => part.Code));
    }

    [Fact]
    public void Work_orders_are_counted_per_status_and_the_counts_add_up_to_the_list()
    {
        var summary = MaintenanceQueries.WorkOrderSummary("status", null, null, null, null);

        Assert.Equal(
            [new CountRow("done", 34), new CountRow("in_progress", 3), new CountRow("open", 3), new CountRow("waiting_parts", 2)],
            summary);
        Assert.Equal(MaintenanceData.WorkOrders.Count, summary.Sum(row => row.Count));
    }

    [Theory]
    [InlineData("type")]
    [InlineData("priority")]
    [InlineData("asset")]
    [InlineData("line")]
    [InlineData("technician")]
    [InlineData("month")]
    public void Every_grouping_counts_each_work_order_once(string groupBy)
    {
        var december = MaintenanceQueries.WorkOrderSummary(groupBy, "2026-12-01", "2026-12-31", null, null);

        Assert.Equal(
            MaintenanceQueries.ListWorkOrders(null, null, null, null, "2026-12-01", "2026-12-31").Count,
            december.Sum(row => row.Count));
    }

    [Fact]
    public void Work_orders_are_counted_only_for_the_type_and_status_asked_for()
    {
        var openBreakdowns = MaintenanceQueries.WorkOrderSummary("asset", null, null, "breakdown", "open");

        Assert.Equal(
            MaintenanceQueries.ListWorkOrders(null, "breakdown", "open", null, null, null).Count,
            openBreakdowns.Sum(row => row.Count));
    }

    [Fact]
    public void Downtime_is_added_up_per_machine_for_the_breakdowns_of_a_period()
    {
        var december = MaintenanceQueries.DowntimeSummary("asset", "2026-12-01", "2026-12-31");

        Assert.Equal(
            [new DowntimeRow("M-02", 1, 42, 42), new DowntimeRow("M-05", 1, 93, 93), new DowntimeRow("M-06", 1, 191, 191)],
            december);
    }

    [Fact]
    public void Downtime_per_month_matches_the_breakdowns_in_the_list()
    {
        var perMonth = MaintenanceQueries.DowntimeSummary("month", null, null);

        Assert.Equal(["2026-10", "2026-11", "2026-12"], perMonth.Select(row => row.Group));
        Assert.Equal(MaintenanceData.WorkOrders.Sum(order => order.DowntimeMinutes), perMonth.Sum(row => row.DowntimeMinutes));
        Assert.Equal(14, perMonth.Sum(row => row.Breakdowns));
    }

    [Fact]
    public void A_summary_needs_a_grouping()
    {
        var error = Assert.Throws<MaintenanceQueryException>(() => MaintenanceQueries.WorkOrderSummary(null, null, null, null, null));

        Assert.Contains("group_by", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void A_summary_names_the_groupings_it_knows()
    {
        var error = Assert.Throws<MaintenanceQueryException>(() => MaintenanceQueries.DowntimeSummary("status", null, null));

        Assert.Contains("technician", error.Message, StringComparison.Ordinal);
    }
}
