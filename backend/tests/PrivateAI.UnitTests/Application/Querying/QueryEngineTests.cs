using System.Globalization;
using PrivateAI.SharedKernel.Charts;
using PrivateAI.SharedKernel.Tables;
using PrivateAI.Sources.Querying;

namespace PrivateAI.UnitTests.Application.Querying;

/// <summary>
/// The generic query engine, run over a small catalog of books instead of employees: the engine, the argument
/// reader, the writer and the chart know fields, never what the items are.
/// </summary>
public sealed class QueryEngineTests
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

    // --- Filters ---

    [Theory]
    [InlineData("Novel", new[] { "Cahaya Timur", "Debu Kota" })]
    [InlineData("novel, sains", new[] { "Atlas Dunia", "Cahaya Timur", "Debu Kota" })]
    [InlineData("Anak atau Sains", new[] { "Atlas Dunia", "Bintang Kecil" })]
    [InlineData("bukan Novel", new[] { "Atlas Dunia", "Bintang Kecil", "Embun Pagi" })]
    [InlineData("kosong", new[] { "Embun Pagi" })]
    [InlineData("nov", new[] { "Cahaya Timur", "Debu Kota" })]
    public void A_category_takes_values_written_another_way_several_values_bukan_and_kosong(string asked, string[] titles)
    {
        var result = Run(("genre", asked));

        Assert.Equal(titles, result.Rows.Select(book => book.Title));
    }

    [Fact]
    public void A_category_value_that_does_not_exist_is_named_with_the_values_there_are()
    {
        var result = Run(("genre", "Komik"));

        Assert.Empty(result.Rows);
        Assert.Equal("There is no genre 'Komik'. The genre values in the data are: Anak, Novel, Sains.", Assert.Single(result.Notes));
    }

    [Theory]
    [InlineData("kota", new[] { "Debu Kota" })]
    [InlineData("BK", new[] { "Bintang Kecil" })]
    [InlineData("bukan pagi", new[] { "Atlas Dunia", "Bintang Kecil", "Cahaya Timur", "Debu Kota" })]
    public void Free_text_is_found_in_part_or_by_initials(string asked, string[] titles) =>
        Assert.Equal(titles, Run(("judul", asked)).Rows.Select(book => book.Title));

    /// <summary>"kalau Novel saja?": the model copies the word that narrows along with the value (measured with llama3.1:8b).</summary>
    [Theory]
    [InlineData("genre", "Novel saja", new[] { "Cahaya Timur", "Debu Kota" })]
    [InlineData("genre", "novel aja", new[] { "Cahaya Timur", "Debu Kota" })]
    [InlineData("genre", "bukan Novel saja", new[] { "Atlas Dunia", "Bintang Kecil", "Embun Pagi" })]
    [InlineData("genre", "fiksi saja", new[] { "Cahaya Timur", "Debu Kota" })]
    [InlineData("genre", "semua saja", new[] { "Atlas Dunia", "Bintang Kecil", "Cahaya Timur", "Debu Kota", "Embun Pagi" })]
    [InlineData("judul", "Debu saja", new[] { "Debu Kota" })]
    [InlineData("tahun_terbit", "2021 saja", new[] { "Cahaya Timur", "Debu Kota" })]
    public void The_word_that_narrows_a_value_is_no_part_of_it(string argument, string asked, string[] titles)
    {
        var result = Run((argument, asked));

        Assert.Equal(titles, result.Rows.Select(book => book.Title));
        Assert.Empty(result.Notes);
    }

    [Fact]
    public void Free_text_that_is_a_category_value_is_read_as_that_category_and_the_model_is_told()
    {
        var result = Run(("judul", "Novel"));

        Assert.Equal(["Cahaya Timur", "Debu Kota"], result.Rows.Select(book => book.Title));
        Assert.Contains("'Novel' is in genre, so it was read as genre, not as judul.", Assert.Single(result.Notes), StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(">300", new[] { "Atlas Dunia", "Cahaya Timur" })]
    [InlineData("100-300", new[] { "Debu Kota", "Embun Pagi" })]
    [InlineData("kurang dari 100", new[] { "Bintang Kecil" })]
    public void A_number_is_compared_as_the_user_wrote_it(string asked, string[] titles) =>
        Assert.Equal(titles, Run(("halaman", asked)).Rows.Select(book => book.Title));

    [Fact]
    public void A_number_that_cannot_be_read_stops_the_query_with_the_forms_it_takes()
    {
        var result = Run(("halaman", "tipis"));

        Assert.NotNull(result.Error);
        Assert.Contains("'halaman' must be a whole number or a comparison", result.Error, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("2021", new[] { "Cahaya Timur", "Debu Kota" })]
    [InlineData("Juni 2021", new[] { "Cahaya Timur" })]
    [InlineData("2019-01-01 sampai 2021-06-30", new[] { "Atlas Dunia", "Cahaya Timur" })]
    [InlineData("kosong", new[] { "Embun Pagi" })]
    public void A_date_is_filtered_by_a_period(string asked, string[] titles) =>
        Assert.Equal(titles, Run(("terbit", asked)).Rows.Select(book => book.Title));

    [Fact]
    public void An_anniversary_in_a_period_is_found_listed_in_date_order_and_says_which_one_it_is()
    {
        var result = Run(("ulang_terbit", "minggu depan"));

        Assert.Equal(["Debu Kota", "Atlas Dunia"], result.Rows.Select(book => book.Title));
        Assert.Equal(
            ["ulang terbit 2026-12-22 (ke-5)", "ulang terbit 2026-12-24 (ke-7)"],
            result.Rows.Select(book => result.Annotations.Single()(book)));
    }

    // --- Order and limit ---

    [Fact]
    public void Sorting_puts_items_without_a_value_last_either_way()
    {
        Assert.Equal(["Cahaya Timur", "Atlas Dunia", "Debu Kota", "Embun Pagi", "Bintang Kecil"], Titles(Run(("urut", "halaman terbanyak"))));
        Assert.Equal(["Atlas Dunia", "Cahaya Timur", "Debu Kota", "Bintang Kecil", "Embun Pagi"], Titles(Run(("urut", "terbit terlama"))));
    }

    [Fact]
    public void A_limit_keeps_the_first_items_and_whoever_ties_with_the_last()
    {
        Book[] shelf = [.. Shelf, new("Fajar", "Novel", 410, null)];

        var result = Run(shelf, ("urut", "halaman terbesar"), ("teratas", "1"));

        Assert.Equal(["Cahaya Timur", "Fajar"], Titles(result));
        Assert.Equal(6, result.Matches.Count);
    }

    // --- Groups and measures ---

    [Fact]
    public void Groups_of_numbers_run_from_the_first_to_the_last_with_the_empty_ones_between()
    {
        var table = Run(("per", "halaman")).Groups!;

        Assert.Equal(["0–99 halaman", "100–199 halaman", "200–299 halaman", "300–399 halaman", "400–499 halaman"], table.Rows.Select(row => row.Label));
        Assert.Equal([1, 1, 1, 1, 1], table.Rows.Select(row => row.Members.Count));
        Assert.Equal([20, 20, 20, 20, 20], table.Rows.Select(row => row.Percent));
    }

    [Fact]
    public void Category_groups_follow_the_rank_and_items_without_a_value_are_counted_apart()
    {
        var table = Run(("per", "genre")).Groups!;

        Assert.Equal(["Anak", "Novel", "Sains"], table.Rows.Select(row => row.Label));
        Assert.Equal([1, 2, 1], table.Rows.Select(row => row.Members.Count));
        Assert.Equal("Embun Pagi", Assert.Single(table.NotRecorded).Title);
        Assert.Equal(100, table.Rows.Sum(row => row.Percent) + table.NotRecordedPercent);
    }

    [Fact]
    public void Two_fields_split_each_group_by_the_values_of_the_second()
    {
        var table = Run(("per", "genre, tahun terbit")).Groups!;

        Assert.Equal(["2019", "2020", "2021", "2022", "2023", "2024"], table.Columns);
        var novel = table.Rows.Single(row => row.Label == "Novel");
        Assert.Equal([0, 0, 2, 0, 0, 0], novel.Split.Select(cell => cell.Count));
    }

    [Fact]
    public void An_average_is_worked_out_per_group_over_the_items_with_a_value()
    {
        var result = Run(("per", "genre"), ("hitung", "rata-rata halaman"));

        Assert.Equal(345, result.Groups!.Rows.Single(row => row.Label == "Novel").Value!.Value);
        Assert.Equal(
            "234", Run(("hitung", "rata-rata halaman")).Overall!.Value.ToString(CultureInfo.InvariantCulture));
    }

    [Fact]
    public void The_largest_value_is_given_with_every_item_that_has_it()
    {
        Book[] shelf = [.. Shelf, new("Fajar", "Novel", 410, null)];

        var overall = Run(shelf, ("hitung", "halaman terbanyak")).Overall!;

        Assert.Equal(410, overall.Value);
        Assert.Equal(["Cahaya Timur", "Fajar"], overall.Holders.Select(book => book.Title));
    }

    [Theory]
    [InlineData(new[] { 2, 2, 2 }, new[] { 34, 33, 33 })]
    [InlineData(new[] { 1, 1, 1, 3 }, new[] { 17, 17, 16, 50 })]
    [InlineData(new[] { 0, 0 }, new[] { 0, 0 })]
    public void Percentages_add_up_to_100(int[] counts, int[] percents) => Assert.Equal(percents, Percents.Of(counts));

    // --- Reading the arguments ---

    [Theory]
    [InlineData("genre", "semua")]
    [InlineData("genre", "-")]
    [InlineData("genre", "genre")]
    [InlineData("genre", "per genre")]
    public void Made_up_values_are_not_used_as_filters(string name, string value) =>
        Assert.Empty(Read((name, value)).Filters);

    [Fact]
    public void An_unknown_argument_is_ignored_with_a_note_naming_the_filters()
    {
        var spec = Read(("warna", "merah"));

        Assert.Equal("'warna' is not a filter and was ignored. The filters are: judul, genre, halaman, tahun_terbit, terbit, ulang_terbit, laris.", Assert.Single(spec.Notes));
    }

    [Theory]
    [InlineData("per", "warna", "'per' must be one or two of: genre, halaman, tahun_terbit")]
    [InlineData("per", "genre, halaman, tahun terbit", "'per' can count per at most two fields")]
    [InlineData("urut", "warna", "'urut' must name what to sort by")]
    [InlineData("hitung", "rata-rata", "'hitung' rata-rata needs a number")]
    [InlineData("hitung", "warna", "'hitung' must be one of")]
    [InlineData("jenis", "peta", "'jenis' must be one of pie, bar")]
    public void An_argument_that_cannot_be_read_is_refused_with_the_choices(string name, string value, string error)
    {
        Assert.Null(QuerySpecReader.TryRead(BookFields.Instance, new Dictionary<string, string> { [name] = value }, out var message));
        Assert.StartsWith(error, message, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("pie", ChartKind.Pie)]
    [InlineData("diagram lingkaran", ChartKind.Pie)]
    [InlineData("batang", ChartKind.Bar)]
    [InlineData("chart", ChartKind.Bar)]
    [InlineData("grafik", ChartKind.Bar)]
    public void A_chart_type_is_read_from_the_users_words(string value, ChartKind kind) => Assert.Equal(kind, Read(("jenis", value)).Chart);

    [Theory]
    [InlineData("3", 3)]
    [InlineData("tiga", 3)]
    [InlineData("top 5", 5)]
    public void A_limit_is_read_from_digits_or_words(string value, int limit) => Assert.Equal(limit, Read(("teratas", value)).Limit);

    // --- Yes-or-no fields, value aliases and conditions ---

    [Theory]
    [InlineData("ya", new[] { "Atlas Dunia", "Cahaya Timur" })]
    [InlineData("laris", new[] { "Atlas Dunia", "Cahaya Timur" })]
    [InlineData("tidak", new[] { "Bintang Kecil", "Debu Kota" })]
    public void A_yes_or_no_field_is_read_from_ya_tidak_or_its_own_name(string asked, string[] titles) =>
        Assert.Equal(titles, Titles(Run(("laris", asked))));

    [Fact]
    public void A_yes_or_no_value_that_cannot_be_read_stops_the_query()
    {
        var result = Run(("laris", "kadang"));

        Assert.Contains("'laris' must be ya or tidak", result.Error, StringComparison.Ordinal);
    }

    [Fact]
    public void A_category_value_can_have_another_name_that_stands_for_several_values()
    {
        Assert.Equal(["Cahaya Timur", "Debu Kota"], Titles(Run(("genre", "fiksi"))));
        Assert.Equal(["Atlas Dunia", "Bintang Kecil"], Titles(Run(("genre", "non fiksi"))));
    }

    [Fact]
    public void A_category_value_that_names_a_condition_on_another_field_is_read_as_that_condition()
    {
        var result = Run(("genre", "laris"));

        Assert.Equal(["Atlas Dunia", "Cahaya Timur"], Titles(result));
        Assert.Contains("'laris' is not a genre; it was read as laris.", result.Notes);
    }

    [Fact]
    public void A_condition_is_counted_per_group_also_where_it_is_zero()
    {
        var table = Run(("per", "genre"), ("hitung", "jumlah laris")).Groups!;

        Assert.Equal(["Anak", "Novel", "Sains"], table.Rows.Select(row => row.Label));
        Assert.Equal([0d, 1d, 1d], table.Rows.Select(row => row.Value!.Value));
    }

    [Fact]
    public void The_share_of_a_condition_is_worked_out_per_group_and_over_every_match()
    {
        var table = Run(("per", "genre"), ("hitung", "persen laris")).Groups!;

        Assert.Equal([0d, 50d, 100d], table.Rows.Select(row => row.Value!.Value));
        Assert.Equal(40, Run(("hitung", "persentase laris")).Overall!.Value);
    }

    [Fact]
    public void A_condition_count_is_written_against_the_size_of_each_group()
    {
        var text = Write(Run(("per", "genre"), ("hitung", "jumlah laris")));

        Assert.Contains("Laris per genre, 5 buku in total:", text, StringComparison.Ordinal);
        Assert.Contains("- Anak: 0 of 1 buku laris", text, StringComparison.Ordinal);
        Assert.Contains("- Novel: 1 of 2 buku laris (50% of all 2 buku laris): Cahaya Timur", text, StringComparison.Ordinal);
    }

    [Fact]
    public void A_share_is_written_with_the_count_it_comes_from()
    {
        Assert.Contains("- Novel: 50% laris (1 of 2 buku)", Write(Run(("per", "genre"), ("hitung", "persen laris"))), StringComparison.Ordinal);
        Assert.Equal("Persen laris of the 5 books: 40% (2 of 5 buku).", Write(Run(("hitung", "persen laris"))));
    }

    [Fact]
    public void A_condition_count_is_drawn_with_its_zeros_and_a_share_only_as_bars()
    {
        var (counted, _) = QueryResultChart.Build(BookFields.Instance, Run(("per", "genre"), ("hitung", "jumlah laris"), ("jenis", "bar")), maxCategories: 40);
        var (share, note) = QueryResultChart.Build(BookFields.Instance, Run(("per", "genre"), ("hitung", "persen laris"), ("jenis", "pie")), maxCategories: 40);

        Assert.Equal([0, 1, 1], Assert.Single(counted!.Series).Values);
        Assert.Equal("Jumlah laris per genre", counted.Title);
        Assert.Equal(ChartKind.Bar, share!.Kind);
        Assert.Equal([0, 50, 100], Assert.Single(share.Series).Values);
        Assert.Contains("A pie chart shows parts of a whole", note, StringComparison.Ordinal);
    }

    // --- Ordering groups by what was counted ---

    [Fact]
    public void Groups_are_ordered_by_their_count_and_the_first_kept_with_whoever_ties()
    {
        Book[] shelf = [.. Shelf, new("Fajar", "Sains", 90, null)];

        Assert.Equal(["Novel"], Run(("per", "genre"), ("urut", "terbanyak"), ("teratas", "1")).Groups!.Rows.Select(row => row.Label));
        Assert.Equal(["Novel", "Sains"], Run(shelf, ("per", "genre"), ("urut", "paling banyak"), ("teratas", "1")).Groups!.Rows.Select(row => row.Label));
        Assert.Equal(["Anak", "Novel", "Sains"], Run(shelf, ("per", "genre"), ("urut", "tersedikit")).Groups!.Rows.Select(row => row.Label));
    }

    [Fact]
    public void Groups_are_ordered_by_the_measure_when_one_is_asked()
    {
        var table = Run(("per", "genre"), ("hitung", "persen laris"), ("urut", "tertinggi"), ("teratas", "1")).Groups!;

        Assert.Equal("Sains", Assert.Single(table.Rows).Label);
    }

    [Fact]
    public void Ordered_groups_say_so_and_how_many_are_listed()
    {
        var text = Write(Run(("per", "genre"), ("urut", "terbanyak"), ("teratas", "1")));

        Assert.StartsWith("Books per genre, 5 in total. Sorted from the most; only the first of 3 is listed:\n- Novel: 2 buku (40%)", text.ReplaceLineEndings("\n"), StringComparison.Ordinal);
    }

    // --- What the model and the user see ---

    [Fact]
    public void Counts_name_only_the_groups_with_items_and_the_empty_ones_in_one_sentence()
    {
        Book[] shelf = [Shelf[1], Shelf[2]];

        var text = Write(Run(shelf, ("per", "halaman")));

        Assert.Equal(
            """
            Books per halaman, 2 in total:
            - 0–99 halaman: 1 buku (50%): Bintang Kecil
            - 400–499 halaman: 1 buku (50%): Cahaya Timur
            Nobody is in 100–199 halaman, 200–299 halaman, 300–399 halaman (0 buku each). The last halaman group is 400–499 halaman.
            """.ReplaceLineEndings("\n"),
            text.ReplaceLineEndings("\n"));
    }

    [Fact]
    public void A_list_names_every_match_before_the_details()
    {
        var text = Write(Run(("genre", "Novel")));

        Assert.StartsWith(
            """
            The library lists 2 books matching genre Novel:
            All 2 of them match the question: Cahaya Timur, Debu Kota.
            - Cahaya Timur; Novel; 410 halaman
            """.ReplaceLineEndings("\n"),
            text.ReplaceLineEndings("\n"),
            StringComparison.Ordinal);
    }

    [Fact]
    public void Nothing_found_is_said_with_what_was_looked_for()
    {
        Assert.Equal("No book in the library matches halaman 1000 halaman or more.", Write(Run(("halaman", ">=1000"))));
    }

    [Fact]
    public void A_pie_of_more_than_six_slices_is_drawn_as_bars_and_the_model_is_told()
    {
        Book[] shelf = [.. Enumerable.Range(0, 7).Select(index => new Book($"Buku {index}", "Novel", index * 100, null))];

        var (chart, note) = QueryResultChart.Build(BookFields.Instance, Run(shelf, ("per", "halaman"), ("jenis", "pie")), maxCategories: 40);

        Assert.Equal(ChartKind.Bar, chart!.Kind);
        Assert.Contains("A pie chart would have 7 slices, so a bar chart was drawn.", note, StringComparison.Ordinal);
        Assert.Equal("Digambar sebagai batang, karena 7 irisan pie sulit dibedakan.", chart.Note);
    }

    [Fact]
    public void A_pie_shows_only_the_groups_with_items()
    {
        var (chart, _) = QueryResultChart.Build(BookFields.Instance, Run(("per", "genre"), ("jenis", "pie")), maxCategories: 40);

        Assert.Equal(ChartKind.Pie, chart!.Kind);
        Assert.Equal(["Anak", "Novel", "Sains"], chart.Categories);
        Assert.Equal([1, 2, 1], Assert.Single(chart.Series).Values);
        Assert.Equal("Jumlah buku per genre", chart.Title);
    }

    [Fact]
    public void Averages_are_drawn_as_rounded_bars_even_when_a_pie_was_asked()
    {
        var (chart, note) = QueryResultChart.Build(
            BookFields.Instance, Run(("per", "genre"), ("hitung", "rata-rata halaman"), ("jenis", "pie")), maxCategories: 40);

        Assert.Equal(ChartKind.Bar, chart!.Kind);
        Assert.Equal([40, 345, 320], Assert.Single(chart.Series).Values);
        Assert.Contains("A pie chart shows parts of a whole, not averages", note, StringComparison.Ordinal);
    }

    [Fact]
    public void Two_fields_are_drawn_as_stacked_bars_one_series_per_value_of_the_second()
    {
        var (chart, _) = QueryResultChart.Build(BookFields.Instance, Run(("per", "genre, tahun terbit"), ("jenis", "bar")), maxCategories: 40);

        Assert.Equal(["Anak", "Novel", "Sains"], chart!.Categories);
        Assert.Equal(["2019", "2021", "2024"], chart.Series.Select(series => series.Name));
        Assert.Equal([0, 2, 0], chart.Series.Single(series => series.Name == "2021").Values);
    }

    /// <summary>Embun Pagi has no genre and no date; drawing it used to end the answer with an error.</summary>
    [Theory]
    [InlineData("genre", "jumlah", "pie")]
    [InlineData("tahun terbit", "jumlah", "bar")]
    [InlineData("genre, tahun terbit", "jumlah", "bar")]
    [InlineData("halaman, genre", "jumlah", "bar")]
    [InlineData("halaman", "tahun terbit terbaru", "bar")]
    public void A_chart_of_what_no_item_has_is_not_drawn_and_the_model_is_told(string per, string measure, string kind)
    {
        var (chart, note) = QueryResultChart.Build(
            BookFields.Instance, Run(("judul", "Embun Pagi"), ("per", per), ("hitung", measure), ("jenis", kind)), maxCategories: 40);

        Assert.Null(chart);
        Assert.Equal("No chart was drawn: what it should show is not recorded for any of these books. Tell the user so.", note);
    }

    [Fact]
    public void A_pie_of_a_condition_that_nothing_meets_is_not_drawn_and_the_model_is_told()
    {
        var (chart, note) = QueryResultChart.Build(
            BookFields.Instance, Run(("genre", "Anak"), ("per", "genre"), ("hitung", "jumlah bestseller"), ("jenis", "pie")), maxCategories: 40);

        Assert.Null(chart);
        Assert.Equal("No chart was drawn: every slice would be 0. Tell the user so.", note);
    }

    [Fact]
    public void Without_a_chart_type_no_chart_is_drawn()
    {
        var (chart, note) = QueryResultChart.Build(BookFields.Instance, Run(("per", "genre")), maxCategories: 40);

        Assert.Null(chart);
        Assert.Null(note);
    }

    private static QuerySpec<Book> Read(params (string Name, string Value)[] arguments) =>
        QuerySpecReader.TryRead(BookFields.Instance, arguments.ToDictionary(argument => argument.Name, argument => argument.Value), out var error)
            ?? throw new InvalidOperationException(error);

    private static QueryResult<Book> Run(params (string Name, string Value)[] arguments) => Run(Shelf, arguments);

    private static QueryResult<Book> Run(IReadOnlyList<Book> shelf, params (string Name, string Value)[] arguments) =>
        QueryEngine.Run(BookFields.Instance, Read(arguments), shelf, Today);

    private static string Write(QueryResult<Book> result) => QueryResultWriter.Write(BookFields.Instance, result, Today, maxItems: 20);

    private static IEnumerable<string> Titles(QueryResult<Book> result) => result.Rows.Select(book => book.Title);
}

/// <summary>A book on a shelf: a data set that is not employees, to show the engine is generic.</summary>
internal sealed record Book(string Title, string? Genre, int? Pages, DateOnly? Published, bool? Bestseller = null);

internal sealed class BookFields : FieldCatalog<Book>
{
    private BookFields()
    {
        Title = new TextField<Book>("judul", "judul", ["title"], book => book.Title, splitValues: true);
        var bestseller = new FlagField<Book>("laris", "laris", ["bestseller", "terlaris"], (book, _) => book.Bestseller);
        Fields =
        [
            Title,
            new CategoryField<Book>("genre", "genre", ["jenis buku"], book => book.Genre, rank: ["Anak", "Novel"],
                aliases: new Dictionary<string, IReadOnlyList<string>> { ["fiksi"] = ["Novel"], ["non fiksi"] = ["Sains", "Anak"] }),
            new NumberField<Book>("halaman", "halaman", ["pages", "tebal"], (book, _) => book.Pages, "halaman", groupSize: 100, firstGroup: 0),
            new NumberField<Book>("tahun_terbit", "tahun terbit", [], (book, _) => book.Published?.Year, string.Empty),
            new DateField<Book>("terbit", "terbit", ["tanggal terbit"], book => book.Published),
            new AnniversaryField<Book>("ulang_terbit", "ulang terbit", [], book => book.Published, "ke-{0}"),
            bestseller,
        ];
        Conditions = [new Condition<Book>("laris", ["laris", "bestseller"], bestseller, "ya")];
    }

    public static BookFields Instance { get; } = new();

    public override IReadOnlyList<Field<Book>> Fields { get; }

    public override IReadOnlyList<Condition<Book>> Conditions { get; }

    public override string Noun => "buku";

    public override (string Singular, string Plural) Items => ("book", "books");

    public override string Source => "the library";

    public override IComparer<Book> DefaultOrder { get; } =
        Comparer<Book>.Create((left, right) => string.CompareOrdinal(left.Title, right.Title));

    public override Field<Book>? ItemField => Title;

    private TextField<Book> Title { get; }

    public override IReadOnlyList<ItemColumn<Book>> Columns { get; } =
    [
        new(new TableColumn("Judul", TableColumnKind.Text), (book, _) => book.Title),
        new(new TableColumn("Genre", TableColumnKind.Text), (book, _) => book.Genre),
        new(new TableColumn("Halaman", TableColumnKind.Number), (book, _) => book.Pages?.ToString(CultureInfo.InvariantCulture)),
        new(new TableColumn("Terbit", TableColumnKind.Date), (book, _) => book.Published?.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)),
    ];

    public override string Name(Book item) => item.Title;

    public override string Identify(Book item) => item.Title;

    public override string Line(Book item, QueryContext context) => $"{item.Title}; {item.Genre}; {item.Pages} halaman";
}
