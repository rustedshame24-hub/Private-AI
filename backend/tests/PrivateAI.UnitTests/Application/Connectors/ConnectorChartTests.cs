using System.Text.Json;
using PrivateAI.SharedKernel.Charts;
using PrivateAI.SharedKernel.Tools;
using PrivateAI.Sources.Connectors;

namespace PrivateAI.UnitTests.Application.Connectors;

/// <summary>
/// A chart drawn from a remote tool's structured rows, by the columns the connector file names. The numbers are the
/// system's, copied by code; when the rows cannot be drawn there is no chart, and the note says why.
/// </summary>
public sealed class ConnectorChartTests
{
    private static readonly ConnectorChartMapping Downtime = new("group", "downtime_minutes", "Downtime (menit)");

    [Fact]
    public void Rows_become_a_bar_chart_of_the_mapped_columns()
    {
        var (chart, note) = ConnectorChart.Build(Downtime, "bar", Rows("""
            [{"group":"M-01","breakdowns":2,"downtime_minutes":120},
             {"group":"M-03","breakdowns":1,"downtime_minutes":45},
             {"group":"M-07","breakdowns":3,"downtime_minutes":210}]
            """));

        Assert.Null(note);
        Assert.Equal(ChartKind.Bar, chart!.Kind);
        Assert.Equal("Downtime (menit)", chart.Title);
        Assert.Equal(["M-01", "M-03", "M-07"], chart.Categories);
        var series = Assert.Single(chart.Series);
        Assert.Equal("Downtime (menit)", series.Name);
        Assert.Equal([120, 45, 210], series.Values);
    }

    [Fact]
    public void The_title_says_what_the_rows_are_per_and_the_file_what_the_numbers_are()
    {
        var (chart, _) = ConnectorChart.Build(new("group", "downtime_minutes", "Downtime") { Unit = "menit" }, "bar", Rows(Many(2)), per: "mesin");

        Assert.Equal(("Downtime per mesin", "menit", "Downtime"), (chart!.Title, chart.Unit, Assert.Single(chart.Series).Name));
    }

    [Theory]
    [InlineData("pie")]
    [InlineData(" Pie ")]
    public void A_pie_is_drawn_when_asked_and_the_slices_fit(string kind)
    {
        var (chart, note) = ConnectorChart.Build(Downtime, kind, Rows(Many(ConnectorChart.MaxPieSlices)));

        Assert.Null(note);
        Assert.Equal(ChartKind.Pie, chart!.Kind);
    }

    [Fact]
    public void Too_many_slices_become_bars_and_the_note_says_so()
    {
        var (chart, note) = ConnectorChart.Build(Downtime, "pie", Rows(Many(ConnectorChart.MaxPieSlices + 1)));

        Assert.Equal(ChartKind.Bar, chart!.Kind);
        Assert.Contains("bars", note, StringComparison.Ordinal);
    }

    [Fact]
    public void One_row_is_one_number_in_the_unit_of_the_file()
    {
        var mapping = Downtime with { Unit = "menit" };

        Assert.Equal(new KeyNumber("1.320", "menit"), ConnectorChart.OnlyNumber(mapping, Rows("""[{"group":"2026-12","downtime_minutes":1320}]""")));
        Assert.Null(ConnectorChart.OnlyNumber(mapping, Rows(Many(2))));
        Assert.Null(ConnectorChart.OnlyNumber(mapping, Rows("""[{"group":"2026-12"}]""")));
        Assert.Null(ConnectorChart.OnlyNumber(mapping, null));
        Assert.Null(ConnectorChart.OnlyNumber(Downtime, Rows(Many(1)))); // a number of what?
    }

    [Theory]
    [InlineData("line", true, 3, ChartKind.Line, null, null)]
    [InlineData("garis", true, 3, ChartKind.Line, null, null)]
    [InlineData("line", false, 3, ChartKind.Bar, "The chart is drawn as bars, not a line: a line shows how something goes over time. Tell the user so.", "Digambar sebagai batang, karena mesin tidak berurutan menurut waktu.")]
    [InlineData("line", true, 1, ChartKind.Bar, "The chart is drawn as bars, not a line: a line needs two points in time, and there is one. Tell the user so.", "Digambar sebagai batang, karena grafik garis butuh setidaknya dua titik waktu.")]
    [InlineData("groupedBar", false, 3, ChartKind.Bar, null, null)] // one number per row: nothing to put side by side
    public void A_line_is_drawn_for_rows_along_time(string kind, bool overTime, int rows, ChartKind drawn, string? said, string? shown)
    {
        var (chart, note) = ConnectorChart.Build(Downtime, kind, Rows(Many(rows)), per: "mesin", overTime: overTime);

        Assert.Equal((drawn, said, shown), (chart!.Kind, note, chart.Note));
    }

    [Fact]
    public void A_label_that_is_a_number_is_written_as_it_is()
    {
        var (chart, _) = ConnectorChart.Build(new("year", "count", "Work order"), "bar", Rows("""[{"year":2025,"count":3},{"year":2026,"count":5}]"""));

        Assert.Equal(["2025", "2026"], chart!.Categories);
    }

    [Theory]
    [InlineData(null, "no data to draw")]
    [InlineData("""{"total":3}""", "no rows")]
    [InlineData("""{"rows":[]}""", "no rows")]
    [InlineData("""{"rows":[{"group":"M-01","count":2}]}""", "'downtime_minutes'")]
    [InlineData("""{"rows":[{"downtime_minutes":2}]}""", "'group'")]
    [InlineData("""{"rows":[{"group":"M-01","downtime_minutes":42.5}]}""", "whole number")]
    [InlineData("""{"rows":[{"group":"M-01","downtime_minutes":"42"}]}""", "whole number")]
    [InlineData("""{"rows":[{"group":"M-01","downtime_minutes":-1}]}""", "whole number")]
    [InlineData("""{"rows":[{"group":" ","downtime_minutes":1}]}""", "'group'")]
    [InlineData("""{"rows":[{"group":null,"downtime_minutes":1}]}""", "'group'")]
    [InlineData("""{"rows":{"group":"M-01"}}""", "no rows")]
    public void No_chart_when_the_rows_cannot_be_charted(string? structured, string because)
    {
        var (chart, note) = ConnectorChart.Build(Downtime, "bar", structured is null ? null : JsonSerializer.Deserialize<JsonElement>(structured));

        Assert.Null(chart);
        Assert.StartsWith("No chart was drawn", note, StringComparison.Ordinal);
        Assert.Contains(because, note, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("scatter")]
    [InlineData("")]
    public void A_kind_there_is_not_is_not_drawn(string kind)
    {
        var (chart, note) = ConnectorChart.Build(Downtime, kind, Rows(Many(3)));

        Assert.Null(chart);
        Assert.Contains($"a chart is a pie, bars or a line, not '{kind}'", note, StringComparison.Ordinal);
    }

    [Fact]
    public void A_chart_with_too_many_bars_is_not_drawn()
    {
        var (chart, note) = ConnectorChart.Build(Downtime, "bar", Rows(Many(ConnectorChart.MaxCategories + 1)));

        Assert.Null(chart);
        Assert.Contains("narrow the question", note, StringComparison.Ordinal);
    }

    [Fact]
    public void Without_a_title_the_value_column_names_the_chart()
    {
        var (chart, _) = ConnectorChart.Build(Downtime with { Title = null }, "bar", Rows(Many(2)));

        Assert.Equal("downtime_minutes", chart!.Title);
    }

    private static JsonElement Rows(string rows) => JsonSerializer.Deserialize<JsonElement>($$"""{"rows":{{rows}}}""");

    private static string Many(int count) =>
        $"[{string.Join(',', Enumerable.Range(1, count).Select(index => $$"""{"group":"M-{{index:00}}","downtime_minutes":{{index * 10}}}"""))}]";
}
