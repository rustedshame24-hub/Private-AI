using PrivateAI.SharedKernel.Tables;
using static PrivateAI.SharedKernel.Tables.TableColumnKind;

namespace PrivateAI.UnitTests.SharedKernel.Tables;

/// <summary>What a table comes down to, counted by code: the model gets only its first rows, and counts badly.</summary>
public sealed class TableFactsTests
{
    private static readonly TableColumn[] Columns = [new("Nomor", Text), new("Status", Text), new("Dikirim", Date), new("Terlambat", Number), new("Berat", Number), new("Catatan", Text)];

    [Fact]
    public void Values_that_come_back_are_counted_over_every_row_the_most_first() =>
        Assert.Equal(
            "Counted over all 4 rows: Status: Terkirim 3, Batal 1; Dikirim: 2026-12-02 to 2026-12-09; Terlambat: 1 rows have one.",
            TableFacts.Of(DataTable.Of(Columns,
            [
                ["D-1", "Terkirim", "2026-12-09", "20", "4", null],
                ["D-2", "Batal", "2026-12-02", null, "8", null],
                ["D-3", "Terkirim", "2026-12-03", null, "2", null],
                ["D-4", "Terkirim", null, null, "5", null],
            ])));

    [Fact]
    public void A_value_that_is_the_same_everywhere_is_a_fact_too() =>
        Assert.Equal("Counted over all 2 rows: Status: Batal 2.", TableFacts.Of(DataTable.Of(Columns[..2], [["D-1", "Batal"], ["D-2", "Batal"]])));

    [Fact]
    public void Names_and_long_lists_say_nothing_at_a_glance()
    {
        Assert.Null(TableFacts.Of(DataTable.Of(Columns[..1], [["D-1"], ["D-2"]])));
        Assert.Null(TableFacts.Of(DataTable.Of(Columns[..1], [.. Enumerable.Range(0, 30).Select(number => new[] { $"D-{number % 7}" })])));
    }

    /// <summary>A count over the rows that are there would be taken for one over all of them.</summary>
    [Fact]
    public void A_table_without_all_its_rows_has_none() =>
        Assert.Null(TableFacts.Of(DataTable.Of(Columns[..2], [.. Enumerable.Range(0, 201).Select(number => new[] { $"D-{number}", "Batal" })])));
}
