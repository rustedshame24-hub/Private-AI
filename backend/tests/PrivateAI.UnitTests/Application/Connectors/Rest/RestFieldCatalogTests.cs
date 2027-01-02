using PrivateAI.Sources.Connectors.Rest;
using PrivateAI.Sources.Querying;

namespace PrivateAI.UnitTests.Application.Connectors.Rest;

/// <summary>What a connector file says about its fields and rows, as the query engine answers with it.</summary>
public sealed class RestFieldCatalogTests
{
    private static readonly QueryContext Today = new(new DateOnly(2026, 12, 20));

    private static readonly RestRow[] Goods =
    [
        WarehouseFile.Item("B-03", "Lakban", "B", bought: new DateOnly(2021, 12, 24)),
        WarehouseFile.Item("B-01", "Kardus besar", "A", note: "jangan ditumpuk", bought: new DateOnly(2016, 3, 5)),
        WarehouseFile.Item("B-12", "Palet kayu", "Gudang luar"),
        WarehouseFile.Item("B-02", "Kardus kecil", "A", bought: new DateOnly(2027, 1, 2)),
    ];

    [Fact]
    public void A_row_is_written_from_its_columns_and_what_is_worked_out_from_them()
    {
        var catalog = Catalog();

        Assert.Equal("Kardus besar (B-01), rak A; umur 10 tahun (dibeli 2016-03-05)", catalog.Line(Goods[1], Today));
        Assert.Equal(("Kardus besar", "Kardus besar, kode B-01"), (catalog.Name(Goods[1]), catalog.Identify(Goods[1])));
        Assert.Equal((" (kode is the item's number)", "barang", ("item", "items"), "the warehouse system"), (catalog.ListNote, catalog.Noun, catalog.Items, catalog.Source));
    }

    [Fact]
    public void A_row_of_a_table_has_the_values_and_what_is_worked_out_from_them()
    {
        Assert.Equal("B-01|Kardus besar|10|2016-03-05|2016", Cells(Catalog(), Goods[1]));
        Assert.Equal("B-12|Palet kayu|-|-|-", Cells(Catalog(), Goods[2]));
    }

    private static string Cells(RestFieldCatalog catalog, RestRow row) => string.Join('|', catalog.Columns.Select(column => column.Cell(row, Today) ?? "-"));

    /// <summary>The other text is for a value that is missing; what it names itself may be missing as well.</summary>
    [Fact]
    public void A_part_whose_value_is_missing_is_written_the_other_way()
    {
        Assert.Equal("Kardus kecil (B-02), rak A; dibeli 2027-01-02", Catalog().Line(Goods[3], Today));
        Assert.Equal("Palet kayu (B-12), rak Gudang luar; dibeli tidak tercatat", Catalog().Line(Goods[2], Today));
    }

    [Fact]
    public void Rows_are_in_the_order_of_the_columns_with_missing_values_last()
    {
        Assert.Equal(["B-01", "B-02", "B-03", "B-12"], Codes(("barang", "")));

        var byDate = Catalog(WarehouseFile.With("\"order\": [\"kode\"]", "\"order\": [\"tglBeli\", \"kode\"]"));
        Assert.Equal(["B-01", "B-03", "B-02", "B-12"], Goods.Order(byDate.DefaultOrder).Select(row => row.Text("kode")));
    }

    [Theory]
    [InlineData("kardus", new[] { "B-01", "B-02" })]
    [InlineData("b01", new[] { "B-01" })]
    [InlineData("12, lakban", new[] { "B-03", "B-12" })]
    [InlineData("semua barang", new[] { "B-01", "B-02", "B-03", "B-12" })] // asksForAll
    [InlineData("data barangnya", new[] { "B-01", "B-02", "B-03", "B-12" })] // a word of ignoresAny
    public void Text_with_a_code_is_found_by_a_part_of_it_or_by_the_whole_code(string asked, string[] codes) => Assert.Equal(codes, Codes(("barang", asked)));

    [Theory]
    [InlineData("daftar pesanan", 4)] // only words of ignoresOnly
    [InlineData("daftar tumpuk", 0)]
    [InlineData("tumpuk", 1)]
    public void Text_with_only_words_that_ask_for_nothing_is_no_filter(string asked, int count) => Assert.Equal(count, Codes(("catatan", asked)).Count);

    [Fact]
    public void A_category_drops_its_prefix_and_is_counted_in_the_order_of_its_ladder()
    {
        Assert.Equal(["B-03"], Codes(("rak", "Rak B")));

        var ladder = Catalog(WarehouseFile.With("\"ladder\": [\"A\", \"B\"]", "\"ladder\": [\"B\", \"A\"]"));
        Assert.Equal(["B", "A", "Gudang luar"], Assert.IsType<CategoryField<RestRow>>(ladder.Find("rak")).Group(Goods, Today).Groups.Select(group => group.Label));
    }

    [Fact]
    public void Years_since_a_date_are_counted_in_groups_from_the_first_one()
    {
        var age = Assert.IsType<NumberField<RestRow>>(Catalog().Find("umur"));

        var buckets = age.Group(Goods, Today);

        Assert.Equal([("0–4 tahun", 1), ("5–9 tahun", 0), ("10–14 tahun", 1)], buckets.Groups.Select(group => (group.Label, group.Members.Count)));
        Assert.Equal(2, buckets.NotRecorded.Count); // no date, and one still to come
        Assert.Equal("whole years on 2026-12-20", age.Explain(Today));
    }

    [Theory]
    [InlineData("tertua", "B-01")]
    [InlineData("termuda", "B-03")]
    public void A_superlative_alone_is_about_the_field_that_names_it(string asked, string code) =>
        Assert.Equal([code], Codes(("urut", asked), ("teratas", "1")));

    [Fact]
    public void A_date_can_be_asked_by_its_year_its_period_and_its_return()
    {
        Assert.Equal(["B-03"], Codes(("tahun_beli", "2021")));
        Assert.Equal(["B-01"], Codes(("tanggal_beli", "Maret 2016")));

        Assert.Contains("ulang tahun beli 2026-12-24 (ke-5)", Write(("ulang_tahun_beli", "Desember")), StringComparison.Ordinal);
    }

    private static RestFieldCatalog Catalog(string json = WarehouseFile.Complete) => new(WarehouseFile.Read(json).Catalog);

    private static List<string?> Codes(params (string Name, string Value)[] arguments) =>
        [.. Run(arguments).Rows.Select(row => row.Text("kode"))];

    private static string Write(params (string Name, string Value)[] arguments) =>
        QueryResultWriter.Write(Catalog(), Run(arguments), Today, maxItems: 20);

    private static QueryResult<RestRow> Run(params (string Name, string Value)[] arguments)
    {
        var catalog = Catalog();
        var spec = QuerySpecReader.TryRead(catalog, arguments.ToDictionary(argument => argument.Name, argument => argument.Value), out var error);
        Assert.Null(error);
        return QueryEngine.Run(catalog, spec!, Goods, Today);
    }
}
