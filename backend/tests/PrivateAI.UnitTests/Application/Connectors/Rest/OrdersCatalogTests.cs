using PrivateAI.SharedKernel.Charts;
using PrivateAI.SharedKernel.Tools;
using PrivateAI.Sources.Connectors.Rest;
using PrivateAI.Sources.Querying;
using static PrivateAI.UnitTests.Application.Connectors.Rest.FakePeriodFeed;

namespace PrivateAI.UnitTests.Application.Connectors.Rest;

/// <summary>
/// What the kinds, conditions and charts of a connector file do, for the orders of a warehouse: nothing of it knows what the
/// rows are. Today is 20 December 2026.
/// </summary>
public sealed class OrdersCatalogTests
{
    private static readonly QueryContext Today = new(new DateOnly(2026, 12, 20));

    private static readonly RestCatalog Orders = OrdersFile.Read().Catalog;

    private static readonly RestRow[] Rows =
    [
        Order("1", "B-01", "Kardus", "A", December(1), sent: "15:20").With(Item("B-01", "Garut", new DateOnly(2020, 1, 5))),
        Order("2", "B-02", "Lakban", "B", December(1), "Tertunda", sent: null, received: null).With(Item("B-02", "Solo")),
        Order("3", "B-01", "Kardus", "A", December(4), sent: "15:00", received: null).With(Item("B-01", "Garut", new DateOnly(2020, 1, 5))),
        Order("4", "B-02", "Lakban", "B", December(8), sent: "10:05").With(Item("B-02", "Solo")),
        Order("5", "B-03", "Tali", "B", December(8), "Batal", sent: null, received: null), // not in the list of goods
    ];

    private readonly RestFieldCatalog _catalog = new(Orders);

    [Fact]
    public void A_row_is_written_with_the_parts_that_are_about_it()
    {
        Assert.Equal(
            [
                "2026-12-01: Kardus (B-01, A) Selesai, terlambat; dikirim 15:20",
                "2026-12-01: Lakban (B-02, B) Tertunda",
                "2026-12-04: Kardus (B-01, A) Selesai; dikirim 15:00",
            ],
            Rows[..3].Select(row => _catalog.Line(row, Today)));
    }

    /// <summary>The limit is written once, at the field; the note of a list reads it there.</summary>
    [Fact]
    public void The_note_of_a_list_names_the_limit_of_the_field() => Assert.Equal(" (terlambat = sent after 15:00)", _catalog.ListNote);

    [Theory]
    [InlineData("terlambat", "ya", "1")] // exactly the limit is not late
    [InlineData("terlambat", "tidak", "3, 4")] // an order that was never sent is neither
    [InlineData("tanpa_jam_terima", "ya", "3")] // only of the orders that are done
    [InlineData("jam_kirim", ">=15:00", "1, 3")]
    [InlineData("menit_terlambat", ">10", "1")]
    [InlineData("hari", "Jumat", "3")]
    [InlineData("minggu", "2026-12-07 s/d 2026-12-13", "4, 5")]
    [InlineData("bulan", "2026-12", "1, 2, 3, 4, 5")]
    [InlineData("status", "belum selesai", "2, 5")]
    [InlineData("status", "yang belum selesai", "2, 5")]
    [InlineData("status", "semua status", "1, 2, 3, 4, 5")]
    [InlineData("asal", "Garut", "1, 3")]
    [InlineData("umur", ">5", "1, 3")]
    [InlineData("barang", "b02", "2, 4")]
    public void A_filter_finds_the_orders_it_asks_for(string field, string value, string numbers) =>
        Assert.Equal(numbers, string.Join(", ", Run((field, value)).Matches.Select(row => row.Text("nomor"))));

    /// <summary>A value the column can have is understood also when no order has it now.</summary>
    [Fact]
    public void A_status_nobody_has_now_is_still_a_status()
    {
        var result = QueryEngine.Run(_catalog, Spec(("status", "batal")), Rows[..1], Today);

        Assert.Equal((0, 0), (result.Matches.Count, result.Notes.Count));
    }

    [Fact]
    public void Orders_are_counted_per_item_with_what_the_file_says_about_a_group()
    {
        var text = Write(Run(("per", "barang")));

        Assert.Contains("- Kardus (B-01): 2 pesanan (40%); selesai 2; terlambat 1 (2026-12-01 15:20)", text, StringComparison.Ordinal);
        Assert.Contains("- Tali (B-03): 1 pesanan (20%); selesai 0; terlambat 0", text, StringComparison.Ordinal);
        Assert.Contains("- 2026-12-01: 2 pesanan (40%); selesai 1; terlambat 1 (Kardus (B-01) 15:20)", Write(Run(("per", "tanggal"))), StringComparison.Ordinal);
        Assert.Contains("- A: 2 pesanan (40%); selesai 2; terlambat 1 (Kardus (B-01) 2026-12-01 15:20)", Write(Run(("per", "rak"))), StringComparison.Ordinal);
    }

    [Fact]
    public void Per_status_the_orders_themselves_are_named() =>
        Assert.Contains("- Batal: 1 pesanan (20%): Tali (B-03) 2026-12-08", Write(Run(("per", "status"))), StringComparison.Ordinal);

    [Fact]
    public void A_list_says_how_many_different_items_it_is_about() =>
        Assert.StartsWith("The warehouse system lists 3 barang with 5 orders (terlambat = sent after 15:00):", Write(Run()), StringComparison.Ordinal);

    [Theory]
    [InlineData("jumlah terlambat", "A 1, B 0")]
    [InlineData("persen selesai", "A 100, B 33")]
    [InlineData("berapa barang", "A 1, B 2")]
    [InlineData("rata-rata jam kirim", "A 910, B 605")]
    public void What_the_file_names_is_worked_out_per_group(string measure, string values) =>
        Assert.Equal(values, string.Join(", ", Run(("per", "rak"), ("hitung", measure)).Groups!.Rows.Select(row => $"{row.Label} {row.Value!.Value}")));

    [Fact]
    public void Only_some_orders_per_day_are_counted_as_the_items_they_are_about()
    {
        Assert.Equal(MeasureKind.Distinct, Run(("per", "tanggal"), ("status", "belum selesai")).Spec.Measure.Kind);
        Assert.Equal(MeasureKind.Count, Run(("per", "tanggal")).Spec.Measure.Kind);
    }

    // --- One number ---

    [Theory]
    [InlineData("5", "pesanan")]
    [InlineData("2", "pesanan", "rak=A")]
    [InlineData("1", "pesanan", "hitung=jumlah terlambat")]
    [InlineData("3", "barang", "hitung=jumlah barang")]
    [InlineData("60%", null, "hitung=persen selesai")]
    [InlineData("13:28", null, "hitung=rata-rata jam kirim")]
    [InlineData("6", "tahun", "hitung=rata-rata umur", "asal=Garut")]
    [InlineData("3", "pesanan", "per=rak", "rak=B")] // the shelf that was asked about
    [InlineData("5", "pesanan", "per=bulan")] // the only month there is
    [InlineData("0", "pesanan", "hitung=jumlah terlambat", "rak=B")]
    public void A_count_of_exactly_one_number_has_it_to_show(string value, string? unit, params string[] asked) =>
        Assert.Equal(new KeyNumber(value, unit), NumberOf(asked));

    [Theory]
    [InlineData("per=rak")]
    [InlineData("per=rak, status", "rak=B")]
    [InlineData("per=status", "barang=B-03")] // one group, and the number would not say that it is "Batal"
    [InlineData("hitung=umur tertinggi")] // the answer is which one
    [InlineData("rak=C")] // nothing was found
    public void Anything_else_has_no_number_to_show(params string[] asked) => Assert.Null(NumberOf(asked));

    // --- Charts ---

    [Fact]
    public void A_pie_of_all_orders_per_shelf_counts_those_the_file_names()
    {
        var (chart, note) = Chart(("per", "rak"), ("jenis", "pie"));

        Assert.Equal("Jumlah selesai per rak: A 2, B 1", chart);
        Assert.StartsWith("The pie chart shows the orders that are done per shelf.", note, StringComparison.Ordinal);
    }

    [Fact]
    public void A_pie_of_all_orders_per_another_field_is_split_per_status_and_the_model_is_told()
    {
        var (chart, note) = Chart(("per", "barang"), ("jenis", "pie"));

        Assert.Equal("Jumlah pesanan per status: Selesai 3, Tertunda 1, Batal 1", chart);
        Assert.StartsWith(Orders.Charts!.SplitNote!, note, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("Jumlah pesanan per rak dan status", "per=rak", "jenis=bar")]
    [InlineData("Jumlah pesanan per rak", "per=rak", "jenis=bar", "terlambat=ya")] // narrowed: drawn as asked
    [InlineData("Jumlah pesanan per rak", "per=rak", "jenis=pie", "status=belum selesai")]
    [InlineData("Jumlah pesanan per rak dan status", "per=rak", "jenis=bar", "status=selesai, tertunda, batal")] // that is all of them
    [InlineData("Jumlah selesai per rak", "per=rak", "jenis=pie", "hitung=persen selesai")] // a share is no part of a whole
    [InlineData("Jumlah pesanan per status", "jenis=pie")]
    public void A_chart_is_drawn_the_way_that_says_something(string title, params string[] asked)
    {
        var result = Run([.. asked.Select(argument => argument.Split('=')).Select(argument => (argument[0], argument[1]))]);

        Assert.Equal(title, QueryResultChart.Build(_catalog, result, 40).Chart!.Title);
    }

    /// <summary>The user reads that in the sentence above the chart; the model has only the note.</summary>
    [Fact]
    public void Only_the_model_is_told_in_the_title_what_it_was_narrowed_to()
    {
        var (chart, note) = QueryResultChart.Build(_catalog, Run(("per", "rak"), ("jenis", "bar"), ("terlambat", "ya")), 40);

        Assert.Equal("Jumlah pesanan per rak", chart!.Title);
        Assert.Contains("\"Jumlah pesanan per rak (terlambat)\"", note, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("pesanan", false, "per=rak", "jenis=bar")]
    [InlineData("pesanan", false, "per=rak", "hitung=jumlah terlambat", "jenis=bar")]
    [InlineData("barang", false, "per=rak", "hitung=jumlah barang", "jenis=bar")]
    [InlineData("%", false, "per=rak", "hitung=persen selesai", "jenis=bar")]
    [InlineData("menit", false, "per=rak", "hitung=rata-rata menit terlambat", "jenis=bar")]
    [InlineData(null, true, "per=rak", "hitung=rata-rata jam kirim", "jenis=bar")]
    public void A_chart_says_what_its_numbers_are(string? unit, bool isTimeOfDay, params string[] asked)
    {
        var chart = QueryResultChart.Build(_catalog, Run([.. asked.Select(argument => argument.Split('=')).Select(argument => (argument[0], argument[1]))]), 40).Chart!;

        Assert.Equal((unit, isTimeOfDay), (chart.Unit, chart.IsTimeOfDay));
    }

    [Theory]
    [InlineData("Jumlah pesanan per tanggal dan status", "per=tanggal")] // every order: a line per status
    [InlineData("Jumlah barang per tanggal", "per=tanggal", "status=selesai")] // only some of them: as the goods they are about
    [InlineData("Jumlah terlambat per tanggal", "per=tanggal", "hitung=jumlah terlambat")]
    [InlineData("Jumlah pesanan per minggu dan rak", "per=minggu, rak")]
    [InlineData("Jumlah pesanan per minggu dan rak", "per=rak, minggu")] // a line goes along time
    [InlineData("Persen selesai per minggu", "per=minggu", "hitung=persen selesai")]
    public void A_line_goes_along_time(string title, params string[] asked)
    {
        var (chart, note) = Drawn([.. asked, "jenis=line"]);

        Assert.Equal((ChartKind.Line, title), (chart.Kind, chart.Title));
        Assert.Equal(chart.Categories.Order(StringComparer.Ordinal), chart.Categories);
        Assert.Equal($"A line chart \"{title}", note![..(title.Length + 14)]);
    }

    [Theory]
    [InlineData(ChartKind.Bar, "A line chart shows how something goes over time, and rak is not about time, so a bar chart was drawn.", "per=rak", "terlambat=tidak")]
    [InlineData(ChartKind.Bar, "A line chart shows how something goes over time, and rak is not about time, so a bar chart was drawn.", "per=rak")]
    [InlineData(ChartKind.Bar, "A line needs two points in time, and there is one bulan, so a bar chart was drawn.", "per=bulan", "terlambat=tidak")]
    [InlineData(ChartKind.Bar, "A line chart shows how something goes over time, and hari is not about time, so a bar chart was drawn.", "per=hari", "terlambat=tidak")]
    public void What_does_not_go_along_time_is_drawn_as_bars_and_the_note_says_why(ChartKind kind, string why, params string[] asked)
    {
        var (chart, note) = Drawn([.. asked, "jenis=line"]);

        Assert.Equal(kind, chart.Kind);
        Assert.StartsWith(why, note, StringComparison.Ordinal);
    }

    /// <summary>"Urut dari yang terbanyak" would take a line back and forth in time.</summary>
    [Fact]
    public void A_line_keeps_the_order_of_time()
    {
        var (chart, _) = Drawn(["per=tanggal", "terlambat=tidak", "urut=terbanyak", "jenis=line"]);

        Assert.Equal(["2026-12-04", "2026-12-08"], chart.Categories);
    }

    [Theory]
    [InlineData(ChartKind.GroupedBar, "per=rak, status", "jenis=grouped bar")]
    [InlineData(ChartKind.GroupedBar, "per=rak", "jenis=grouped bar")] // split per status, as every chart of all orders
    [InlineData(ChartKind.Bar, "per=rak, status", "jenis=bar")]
    [InlineData(ChartKind.Bar, "per=rak", "jenis=grouped bar", "terlambat=ya")] // one thing: nothing to put side by side
    public void Bars_stand_side_by_side_only_when_asked(ChartKind kind, params string[] asked) => Assert.Equal(kind, Drawn(asked).Chart.Kind);

    [Fact]
    public void A_line_may_have_more_points_than_a_chart_has_bars()
    {
        RestRow[] rows = [.. Enumerable.Range(0, 60).Select(day => Order($"{day}", "B-01", "Kardus", "A", December(1).AddDays(-day)))];
        QueryResult<RestRow> Of(string kind) => QueryEngine.Run(_catalog, Spec(("per", "tanggal"), ("tanpa_jam_terima", "tidak"), ("jenis", kind)), rows, Today);

        Assert.Equal(60, QueryResultChart.Build(_catalog, Of("line"), 40).Chart!.Categories.Count);
        Assert.Null(QueryResultChart.Build(_catalog, Of("bar"), 40).Chart);
    }

    // --- The system's counts ---

    [Fact]
    public void Counts_are_added_up_and_given_per_status_when_nothing_else_is_asked()
    {
        var catalog = new RestFieldCatalog(Orders.Rollup!.Catalog);
        RestRow[] counts = [Count("2026-11", "A", "Selesai", 40), Count("2026-12", "A", "Selesai", 27), Count("2026-12", "B", "Tertunda", 3), Count("2026-12", "B", "Batal", 10)];

        string Text(params (string Name, string Value)[] asked) => QueryResultWriter.Write(
            catalog, QueryEngine.Run(catalog, QuerySpecReader.TryRead(catalog, asked.ToDictionary(), out _)!, counts, Today), Today, maxItems: 40).ReplaceLineEndings("\n");

        Assert.Equal("Orders per status, 80 in total:\n- Selesai: 67 pesanan (84%)\n- Tertunda: 3 pesanan (4%)\n- Batal: 10 pesanan (12%)", Text());
        Assert.Contains("- B: 13 pesanan (16%); selesai 0", Text(("per", "rak")), StringComparison.Ordinal);
        Assert.Contains("- 2026-11: 40 pesanan (50%); selesai 40", Text(("per", "bulan")), StringComparison.Ordinal);
    }

    /// <summary>"Selesai" comes before "Batal", as in the file, and 9 before 10.</summary>
    [Fact]
    public void Rows_are_ordered_by_the_values_as_the_file_lists_them_and_numbers_by_size()
    {
        var catalog = new RestFieldCatalog(Orders.Rollup!.Catalog with { Order = ["status", "jumlah"] });
        RestRow[] counts = [Count("2026-12", "A", "Batal", 1), Count("2026-12", "A", "Selesai", 10), Count("2026-12", "B", "Selesai", 9)];

        Assert.Equal([9, 10, 1], counts.Order(catalog.DefaultOrder).Select(row => row.Number("jumlah")!.Value));
    }

    [Fact]
    public void The_joined_list_is_only_needed_for_what_is_in_it()
    {
        Assert.True(_catalog.NeedsJoined(Spec(("asal", "Garut"))));
        Assert.True(_catalog.NeedsJoined(Spec(("per", "umur"))));
        Assert.True(_catalog.NeedsJoined(Spec(("hitung", "rata-rata umur"))));
        Assert.False(_catalog.NeedsJoined(Spec(("rak", "A"), ("per", "status"), ("hitung", "jumlah terlambat"))));
    }

    [Fact]
    public void The_period_is_a_filter_on_the_day()
    {
        var spec = Spec();

        var result = QueryEngine.Run(_catalog, spec with { Filters = [_catalog.PeriodFilter(December(1), December(4))] }, Rows, Today);

        Assert.Equal((3, "tanggal from 2026-12-01 to 2026-12-04"), (result.Matches.Count, Assert.Single(result.Filters)));
    }

    /// <summary>The user reads it with the chart; the model is told apart from that.</summary>
    [Theory]
    [InlineData("per=minggu;jenis=line", null)]
    [InlineData("per=rak;jenis=bar", null)]
    [InlineData("per=rak;jenis=line", "Digambar sebagai batang, karena rak tidak berurutan menurut waktu.")]
    [InlineData("per=rak,status;jenis=line", "Digambar sebagai batang, karena rak tidak berurutan menurut waktu.")]
    [InlineData("per=minggu;terlambat=ya;jenis=line", "Digambar sebagai batang, karena grafik garis butuh setidaknya dua titik waktu.")]
    [InlineData("per=rak;hitung=rata-rata jam kirim;jenis=pie", "Digambar sebagai batang, karena pie hanya untuk bagian dari satu keseluruhan.")]
    [InlineData("per=rak,status;jenis=pie", "Digambar sebagai batang bertumpuk, karena pie hanya bisa dibagi menurut satu hal.")]
    public void A_chart_of_another_kind_says_why_to_the_user(string asked, string? note) => Assert.Equal(note, Drawn(asked.Split(';')).Chart.Note);

    private (string Chart, string? Note) Chart(params (string Name, string Value)[] asked)
    {
        var (chart, note) = QueryResultChart.Build(_catalog, Run(asked), 40);
        return ($"{chart!.Title}: {string.Join(", ", chart.Categories.Zip(Assert.Single(chart.Series).Values, (label, value) => $"{label} {value}"))}", note);
    }

    private KeyNumber? NumberOf(string[] asked) =>
        QueryKeyNumber.Of(_catalog, Run([.. asked.Select(argument => argument.Split('=')).Select(argument => (argument[0], argument[1]))]));

    private (MessageChart Chart, string? Note) Drawn(string[] asked)
    {
        var (chart, note) = QueryResultChart.Build(_catalog, Run([.. asked.Select(argument => argument.Split('=')).Select(argument => (argument[0], argument[1]))]), 40);
        return (chart!, note);
    }

    private string Write(QueryResult<RestRow> result) => QueryResultWriter.Write(_catalog, result, Today, maxItems: 40);

    private QueryResult<RestRow> Run(params (string Name, string Value)[] asked) => QueryEngine.Run(_catalog, Spec(asked), Rows, Today);

    private QuerySpec<RestRow> Spec(params (string Name, string Value)[] asked)
    {
        var spec = QuerySpecReader.TryRead(_catalog, asked.ToDictionary(), out var error);
        Assert.Null(error);
        return spec!;
    }

    private static DateOnly December(int day) => new(2026, 12, day);
}
