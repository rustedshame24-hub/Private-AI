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
            "Counted over all 4 rows: Status: Terkirim in 3 rows, Batal in 1; Dikirim: in 3 rows, 2026-12-02 to 2026-12-09; Terlambat: in 1 rows; Berat: 2 to 10.5. "
            + "Nothing was added up: a total that is not in the data is not known.",
            TableFacts.Of(DataTable.Of(Columns,
            [
                ["D-1", "Terkirim", "2026-12-09", "20", "4", null],
                ["D-2", "Batal", "2026-12-02", null, "10.5", null],
                ["D-3", "Terkirim", "2026-12-03", null, "2", null],
                ["D-4", "Terkirim", null, null, "5", null],
            ])));

    [Fact]
    public void A_value_that_is_the_same_everywhere_is_a_fact_too() =>
        Assert.StartsWith("Counted over all 2 rows: Status: Batal in 2 rows. ", TableFacts.Of(DataTable.Of(Columns[..2], [["D-1", "Batal"], ["D-2", "Batal"]])), StringComparison.Ordinal);

    [Theory]
    [InlineData(Time, "07:40", "08:40", "07:40 to 08:40")]
    [InlineData(Number, "9", "12", "9 to 12")] // as numbers, not as text
    [InlineData(Number, "9", "9", null)]
    [InlineData(Number, "9", "banyak", null)] // what the system wrote is not what the column says
    [InlineData(Moment, "2026-11", "2026-12", null)] // what the rows are per
    public void A_column_of_numbers_or_times_has_the_first_and_the_last(TableColumnKind kind, string one, string another, string? range)
    {
        var facts = TableFacts.Of(DataTable.Of([new("Nilai", kind)], [[another], [one]]));

        Assert.Equal(range is null, facts is null);
        Assert.Contains(range is null ? string.Empty : $"Nilai: {range}.", facts ?? string.Empty, StringComparison.Ordinal);
    }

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
