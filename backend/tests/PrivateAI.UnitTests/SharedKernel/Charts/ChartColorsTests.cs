using PrivateAI.SharedKernel.Charts;

namespace PrivateAI.UnitTests.SharedKernel.Charts;

/// <summary>Which color of the palette each part of a chart gets: a value that always has the same one keeps it in every chart.</summary>
public sealed class ChartColorsTests
{
    private static readonly string[] Statuses = ["Selesai", "Tertunda", "Batal"];

    [Fact]
    public void A_value_with_a_place_of_its_own_keeps_its_color_wherever_it_is_drawn()
    {
        var colors = Of(Chart(["Batal", "Selesai"], [new("Pesanan", [3, 1])], ChartKind.Pie));

        Assert.Equal([3, 1], colors.Categories);
    }

    [Fact]
    public void Other_values_take_the_colors_in_order_and_past_the_last_there_is_none() =>
        Assert.Equal(
            [1, 2, 3, 4, 5, 6, null],
            Of(Chart(["A", "B", "C", "D", "E", "F", "Lainnya (2 rak)"], [new("Pesanan", [7, 6, 5, 4, 3, 2, 1])], ChartKind.Pie)).Categories);

    [Fact]
    public void A_value_without_a_place_never_takes_the_color_of_one_that_has() =>
        Assert.Equal([2, 1, 3], Of(Chart(["Dikirim", "Selesai", "Hilang"], [new("Pesanan", [3, 2, 1])], ChartKind.Pie)).Categories);

    [Fact]
    public void The_parts_of_bars_follow_their_series() =>
        Assert.Equal([1, 3], Of(Chart(["Rak A", "Rak B"], [new("Selesai", [3, 1]), new("Batal", [0, 1])])).Series);

    /// <summary>"Jumlah batal per rak": every bar is the same status.</summary>
    [Fact]
    public void Bars_of_one_value_are_all_in_its_color()
    {
        var colors = Of(Chart(["Rak A", "Rak B"], [new("Batal", [3, 1])]));

        Assert.Equal([3, 3], colors.Categories);
        Assert.Equal([3], colors.Series);
    }

    private static ChartColors Of(MessageChart chart) => ChartColors.Of(chart, name => Array.IndexOf(Statuses, name) is var index and >= 0 ? index + 1 : null);

    private static MessageChart Chart(IReadOnlyList<string> categories, IReadOnlyList<ChartSeries> series, ChartKind kind = ChartKind.Bar) =>
        new(kind, "Jumlah pesanan", categories, series);
}
