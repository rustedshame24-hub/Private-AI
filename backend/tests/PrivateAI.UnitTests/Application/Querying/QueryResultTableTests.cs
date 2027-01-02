using PrivateAI.SharedKernel.Tables;
using PrivateAI.Sources.Querying;
using static PrivateAI.SharedKernel.Tables.TableColumnKind;

namespace PrivateAI.UnitTests.Application.Querying;

/// <summary>The table of what the query engine found: every row, or a row per group with its numbers. All of it is filled in by code.</summary>
public sealed class QueryResultTableTests
{
    private static readonly QueryContext Today = new(new DateOnly(2026, 12, 20));

    private static readonly Book[] Shelf =
    [
        new("Atlas Dunia", "Sains", 320, new DateOnly(2019, 12, 24), Bestseller: true),
        new("Bintang Kecil", "Anak", 40, new DateOnly(2024, 1, 5), Bestseller: false),
        new("Cahaya Timur", "Novel", 410, new DateOnly(2021, 6, 1), Bestseller: true),
        new("Debu Kota", "Novel", 280, new DateOnly(2021, 12, 22), Bestseller: false),
        new("Embun Pagi", null, 120, null),
    ];

    [Fact]
    public void A_list_has_every_row_in_the_order_asked_with_the_columns_of_the_catalog()
    {
        var table = Table(("urut", "halaman terbanyak"))!;

        Assert.Equal([new("Judul", Text), new("Genre", Text), new("Halaman", Number), new("Terbit", Date)], table.Columns);
        Assert.Equal(
            ["Cahaya Timur|Novel|410|2021-06-01", "Atlas Dunia|Sains|320|2019-12-24", "Debu Kota|Novel|280|2021-12-22", "Embun Pagi|-|120|-", "Bintang Kecil|Anak|40|2024-01-05"],
            Rows(table));
        Assert.False(table.MayBeSaved);
    }

    /// <summary>The model gets a limited number of rows; the table does not depend on that, only on how many were asked for.</summary>
    [Fact]
    public void Only_the_rows_that_were_asked_for_are_in_it() =>
        Assert.Equal(["Cahaya Timur", "Atlas Dunia"], Table(("urut", "halaman terbanyak"), ("teratas", "2"))!.Rows.Select(row => row[0]));

    [Fact]
    public void What_a_filter_says_about_each_row_is_a_column_of_its_own()
    {
        var table = Table(("ulang_terbit", "minggu depan"))!;

        Assert.Equal(new TableColumn("Keterangan", Text), table.Columns[^1]);
        Assert.Equal(["ulang terbit 2026-12-22 (ke-5)", "ulang terbit 2026-12-24 (ke-7)"], table.Rows.Select(row => row[^1]));
    }

    [Fact]
    public void Counts_have_a_row_per_group_with_its_share_and_may_be_saved()
    {
        var table = Table(("per", "genre"))!;

        Assert.Equal([new("Genre", Text), new("Jumlah", Number) { Unit = "buku" }, new("Persen", Number) { Unit = "%" }], table.Columns);
        Assert.Equal(["Anak|1|20", "Novel|2|40", "Sains|1|20", "Tidak tercatat|1|20"], Rows(table));
        Assert.True(table.MayBeSaved);
    }

    [Fact]
    public void Counts_per_two_things_have_a_column_for_each_value_of_the_second()
    {
        var table = Table(("per", "genre, tahun_terbit"))!;

        Assert.Equal(["Genre", "2019", "2020", "2021", "2022", "2023", "2024", "Jumlah"], table.Columns.Select(column => column.Name));
        Assert.Equal(["Anak|0|0|0|0|0|1|1", "Novel|0|0|2|0|0|0|2", "Sains|1|0|0|0|0|0|1", "Tidak tercatat|-|-|-|-|-|-|1"], Rows(table));
    }

    [Fact]
    public void What_was_worked_out_per_group_is_told_with_what_it_was_worked_out_from()
    {
        var average = Table(("per", "genre"), ("hitung", "rata-rata halaman"))!;
        Assert.Equal([new("Genre", Text), new("Rata-rata halaman", Number), new("Dari", Number) { Unit = "buku" }], average.Columns);
        Assert.Equal(["Anak|40|1", "Novel|345|2", "Sains|320|1"], Rows(average));

        var counted = Table(("per", "genre"), ("hitung", "jumlah laris"))!;
        Assert.Equal([new("Genre", Text), new("Jumlah laris", Number) { Unit = "buku" }, new("Dari", Number) { Unit = "buku" }], counted.Columns);
        Assert.Equal(["Anak|0|1", "Novel|1|2", "Sains|1|1"], Rows(counted));

        var share = Table(("per", "genre"), ("hitung", "persen laris"))!;
        Assert.Equal([new("Genre", Text), new("Persen laris", Number) { Unit = "%" }, new("Laris", Number) { Unit = "buku" }, new("Dari", Number) { Unit = "buku" }], share.Columns);
        Assert.Equal(["Anak|0|0|1", "Novel|50|1|2", "Sains|100|1|1"], Rows(share));
    }

    /// <summary>The largest of a group is someone or something, so its name is in the table, and the table is not saved.</summary>
    [Fact]
    public void The_largest_per_group_is_named()
    {
        var table = Table(("per", "genre"), ("hitung", "halaman terbanyak"))!;

        Assert.Equal(["Genre", "Halaman tertinggi", "Judul"], table.Columns.Select(column => column.Name));
        Assert.Equal(["Anak|40|Bintang Kecil", "Novel|410|Cahaya Timur", "Sains|320|Atlas Dunia"], Rows(table));
        Assert.False(table.MayBeSaved);
    }

    [Fact]
    public void One_number_or_nothing_is_no_table()
    {
        Assert.Null(Table(("hitung", "rata-rata halaman")));
        Assert.Null(Table(("genre", "Komik")));
    }

    private static DataTable? Table(params (string Name, string Value)[] arguments)
    {
        var spec = QuerySpecReader.TryRead(BookFields.Instance, arguments.ToDictionary(argument => argument.Name, argument => argument.Value), out var error)
            ?? throw new InvalidOperationException(error);
        return QueryResultTable.Build(BookFields.Instance, QueryEngine.Run(BookFields.Instance, spec, Shelf, Today), Today);
    }

    private static IEnumerable<string> Rows(DataTable table) => table.Rows.Select(row => string.Join('|', row.Select(cell => cell ?? "-")));
}
