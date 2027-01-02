using PrivateAI.SharedKernel.Tools;
using PrivateAI.Sources.Connectors;
using PrivateAI.Sources.Connectors.Rest;

namespace PrivateAI.UnitTests.Application.Connectors.Rest;

/// <summary>
/// What a question to a system with a REST API looked up, in a sentence for the user. Everything in it comes from the connector
/// file, so a system the page has never heard of reads as well as any other. Today is Sunday 20 December 2026.
/// </summary>
public sealed class RestLookupsTests
{
    private static readonly DateOnly Today = new(2026, 12, 20);

    private const string Shown = """
        "list": { "name": "daftar_pesanan", "shown": { "title": "Daftar pesanan", "all": "Seluruh pesanan", "counts": "baris pesanan" },
        """;

    private static readonly ILookupView Orders = Of(OrdersFile.Read());
    private static readonly ILookupView Goods = Of(WarehouseFile.Read());

    [Fact]
    public void A_list_says_which_rows_of_which_days_it_has() =>
        Assert.Equal(
            new LookupText("Pesanan B-01, rak A, status tertunda, 1–18 Des 2026: 42 pesanan", new DateOnly(2026, 12, 1), new DateOnly(2026, 12, 18)),
            Orders.Describe(Call("daftar_pesanan", 42, ("barang", "B-01"), ("rak", "A"), ("status", "tertunda"), ("dari", "2026-12-01"), ("sampai", "2026-12-18"))));

    [Fact]
    public void Without_a_filter_it_says_that_it_is_about_all_of_them()
    {
        Assert.Equal("Pesanan semua pesanan, 2 Des 2026: 1 pesanan", Sentence(Orders, "daftar_pesanan", 1, ("dari", "2026-12-02"), ("sampai", "2026-12-02")));
        Assert.Equal("Gudang: 6 barang", Sentence(Goods, "daftar_barang", 6, ("rak", "-"), ("barang", "semua barang")));
    }

    [Fact]
    public void The_file_may_say_how_its_list_is_called()
    {
        var named = Of(OrdersFile.Read(OrdersFile.With("\"list\": { \"name\": \"daftar_pesanan\",", Shown)));

        Assert.Equal("Seluruh pesanan, 2 Des 2026: 1 baris pesanan", Sentence(named, "daftar_pesanan", 1, ("dari", "2026-12-02")));
        Assert.Equal("Daftar pesanan rak A, 2 Des 2026: 1 baris pesanan", Sentence(named, "daftar_pesanan", 1, ("rak", "A"), ("dari", "2026-12-02")));
    }

    [Theory]
    [InlineData("rak", null, "Jumlah pesanan per rak, 1–31 Des 2026: 84 pesanan")]
    [InlineData("rak, status", null, "Jumlah pesanan per rak dan status, 1–31 Des 2026: 84 pesanan")]
    [InlineData("rak", "persen selesai", "Persen selesai per rak, 1–31 Des 2026: dari 84 pesanan")]
    [InlineData("rak", "jumlah barang", "Jumlah barang per rak, 1–31 Des 2026: dari 84 pesanan")]
    [InlineData("rak", "rata-rata jam kirim", "Rata-rata jam kirim per rak, 1–31 Des 2026: dari 84 pesanan")]
    [InlineData(null, "jumlah terlambat", "Jumlah terlambat, 1–31 Des 2026: dari 84 pesanan")]
    public void A_count_says_what_was_counted_per_what(string? per, string? measure, string sentence) =>
        Assert.Equal(sentence, Sentence(Orders, "jumlah_pesanan", 84, ("dari", "2026-12-01"), ("sampai", "2026-12-31"), ("per", per), ("hitung", measure), ("jenis", per is null ? null : "pie")));

    [Fact]
    public void A_count_says_what_it_was_narrowed_to()
    {
        Assert.Equal("Jumlah barang per umur, rak A: 2 barang", Sentence(Goods, "jumlah_barang", 2, ("per", "umur"), ("rak", "A")));
        Assert.Equal(
            "Jumlah pesanan per rak, terlambat, 1–31 Des 2026: 3 pesanan",
            Sentence(Orders, "jumlah_pesanan", 3, ("per", "rak"), ("terlambat", "ya"), ("dari", "2026-12-01"), ("sampai", "2026-12-31")));
        Assert.Equal(
            "Jumlah pesanan per rak, tidak terlambat, 1–31 Des 2026: 3 pesanan",
            Sentence(Orders, "jumlah_pesanan", 3, ("per", "rak"), ("terlambat", "tidak"), ("dari", "2026-12-01"), ("sampai", "2026-12-31")));
    }

    [Fact]
    public void An_order_and_a_number_of_rows_are_said_as_they_were_asked() =>
        Assert.Equal("Gudang rak A, urut umur tertua, 3 teratas: 3 barang", Sentence(Goods, "daftar_barang", 3, ("rak", "A"), ("urut", "umur tertua"), ("teratas", "3")));

    /// <summary>A period in words is of the day it was asked on, also when the conversation is read a year later.</summary>
    [Fact]
    public void A_period_in_words_becomes_its_days() =>
        Assert.Equal(
            ("Pesanan semua pesanan, 1–30 Nov 2026: tidak ditemukan", new DateOnly(2026, 11, 1)),
            Orders.Describe(Call("daftar_pesanan", 0, ("dari", "bulan lalu"))) is { } text ? (text.Text, text.From) : default);

    [Fact]
    public void It_says_when_the_system_could_not_be_asked() =>
        Assert.Equal("Gudang rak A: gagal diambil", Goods.Describe(Call("daftar_barang", 0, ("rak", "A")) with { Succeeded = false })!.Text);

    /// <summary>What cannot be read was refused when it was asked; it is then shown as the model wrote it.</summary>
    [Fact]
    public void What_cannot_be_read_is_shown_as_it_was_called()
    {
        Assert.Equal("jumlah_barang (per sepatu): gagal diambil", Goods.Describe(Call("jumlah_barang", 0, ("per", "sepatu")) with { Succeeded = false })!.Text);
        Assert.Equal("daftar_pesanan (rak A): gagal diambil", Orders.Describe(Call("daftar_pesanan", 0, ("rak", "A")) with { Succeeded = false })!.Text);
        Assert.Equal("cari_barang (rak A): 2 baris", Sentence(Goods, "cari_barang", 2, ("rak", "A")));
    }

    [Fact]
    public void Asking_what_can_be_asked_looks_nothing_up() => Assert.Null(Goods.Describe(Call("bantuan_barang", 0)));

    [Theory]
    [InlineData("Selesai", 1)]
    [InlineData("Tertunda", 2)]
    [InlineData("Batal", 3)]
    [InlineData("batal", 3)]
    [InlineData("Senin", null)]
    public void A_value_has_the_place_the_file_gives_it(string value, int? place) => Assert.Equal(place, Orders.PlaceOf(value));

    private static ILookupView Of(RestConnectorDefinition definition) => ConnectorLookups.Of(definition);

    private static string? Sentence(ILookupView lookups, string tool, int records, params (string Name, string? Value)[] arguments) =>
        lookups.Describe(Call(tool, records, arguments))?.Text;

    private static Lookup Call(string tool, int records, params (string Name, string? Value)[] arguments) =>
        new(
            tool,
            arguments.Where(argument => argument.Value is not null).ToDictionary(argument => argument.Name, argument => argument.Value!),
            Succeeded: true,
            records,
            Today);
}
