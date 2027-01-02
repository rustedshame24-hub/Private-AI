using PrivateAI.SharedKernel.Tables;

namespace PrivateAI.UnitTests.SharedKernel.Tables;

public sealed class DataTableTests
{
    private static readonly TableColumn[] Columns = [new("Rak", TableColumnKind.Text), new("Jumlah", TableColumnKind.Number)];

    [Fact]
    public void A_long_table_keeps_its_first_rows_and_says_how_many_there_are()
    {
        var table = DataTable.Of(Columns, [.. Enumerable.Range(1, 1320).Select(number => new[] { "A", $"{number}" })]);

        Assert.Equal((DataTable.MaxRows, 1320), (table.Rows.Count, table.TotalRows));
        Assert.Equal("200", table.Rows[^1][1]);
    }

    /// <summary>Whether a table may be saved is said by who makes it: one that does not say it may hold anything.</summary>
    [Fact]
    public void A_table_may_not_be_saved_unless_it_says_so() => Assert.False(DataTable.Of(Columns, [["A", "1"]]).MayBeSaved);

    [Fact]
    public void Every_row_has_a_cell_for_every_column()
    {
        Assert.Throws<ArgumentException>(() => DataTable.Of(Columns, [["A"]]));
        Assert.Throws<ArgumentException>(() => DataTable.Of([], []));
        Assert.Throws<ArgumentException>(() => new DataTable(Columns, [["A", "1"]], TotalRows: 0));
        Assert.Throws<ArgumentException>(() => new TableColumn(" ", TableColumnKind.Text));
    }
}
