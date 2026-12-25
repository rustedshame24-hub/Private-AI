using PrivateAI.Domain.Conversations;
using PrivateAI.SharedKernel.Charts;

namespace PrivateAI.UnitTests.Domain;

/// <summary>
/// A chart shown with a reply (for example attendance days per status). Its numbers are counted by code, and
/// it is stored with the tool call that made it, so it must always be drawable: one value per category.
/// </summary>
public sealed class MessageChartTests
{
    private static readonly string[] Statuses = ["Hadir", "Sakit", "Cuti"];

    [Fact]
    public void A_pie_has_one_series_with_a_value_per_slice()
    {
        var chart = new MessageChart(ChartKind.Pie, "Jumlah hari per status", Statuses, [new("Hari", [79, 2, 3])]);

        Assert.Equal(ChartKind.Pie, chart.Kind);
        Assert.Equal(Statuses, chart.Categories);
        Assert.Equal([79, 2, 3], Assert.Single(chart.Series).Values);
    }

    [Fact]
    public void A_bar_chart_may_stack_several_series()
    {
        var chart = new MessageChart(
            ChartKind.Bar,
            "Jumlah hari per karyawan",
            ["Budi Santoso (K-001)", "Siti Aminah (K-002)"],
            [new("Hadir", [13, 11]), new("Sakit", [0, 2]), new("Cuti", [1, 1])]);

        Assert.Equal(["Hadir", "Sakit", "Cuti"], chart.Series.Select(series => series.Name));
    }

    [Fact]
    public void A_pie_with_more_than_one_series_is_refused()
    {
        Assert.Throws<ArgumentException>(
            () => new MessageChart(ChartKind.Pie, "Status", Statuses, [new("Hadir", [1, 0, 0]), new("Sakit", [0, 1, 0])]));
    }

    [Fact]
    public void Every_series_needs_exactly_one_value_per_category()
    {
        Assert.Throws<ArgumentException>(() => new MessageChart(ChartKind.Bar, "Status", Statuses, [new("Hari", [79, 2])]));
    }

    [Fact]
    public void A_chart_needs_categories_and_series()
    {
        Assert.Throws<ArgumentException>(() => new MessageChart(ChartKind.Bar, "Status", [], [new("Hari", [])]));
        Assert.Throws<ArgumentException>(() => new MessageChart(ChartKind.Bar, "Status", Statuses, []));
    }

    [Theory]
    [InlineData("")]
    [InlineData("  ")]
    public void Title_category_and_series_names_cannot_be_blank(string blank)
    {
        Assert.Throws<ArgumentException>(() => new MessageChart(ChartKind.Pie, blank, Statuses, [new("Hari", [1, 2, 3])]));
        Assert.Throws<ArgumentException>(() => new MessageChart(ChartKind.Pie, "Status", ["Hadir", blank], [new("Hari", [1, 2])]));
        Assert.Throws<ArgumentException>(() => new ChartSeries(blank, [1]));
    }

    [Fact]
    public void Counts_cannot_be_negative()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => new ChartSeries("Hari", [3, -1]));
    }

    [Fact]
    public void Later_changes_to_the_given_lists_do_not_change_the_chart()
    {
        List<string> categories = ["Hadir"];
        List<int> values = [5];
        var chart = new MessageChart(ChartKind.Pie, "Status", categories, [new("Hari", values)]);

        categories[0] = "Sakit";
        values[0] = 99;

        Assert.Equal("Hadir", chart.Categories[0]);
        Assert.Equal(5, chart.Series[0].Values[0]);
    }

    [Fact]
    public void A_tool_call_keeps_the_chart_it_made_and_has_none_otherwise()
    {
        var chart = new MessageChart(ChartKind.Pie, "Status", Statuses, [new("Hari", [79, 2, 3])]);
        var arguments = new Dictionary<string, string> { ["dari"] = "2026-12-01" };

        Assert.Same(chart, new MessageToolCall("grafik_absensi", arguments, Succeeded: true, RecordCount: 84, chart).Chart);
        Assert.Null(new MessageToolCall("cari_absensi", arguments, Succeeded: true, RecordCount: 84).Chart);
    }
}
