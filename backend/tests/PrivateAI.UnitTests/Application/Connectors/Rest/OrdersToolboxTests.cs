using PrivateAI.SharedKernel.Charts;
using PrivateAI.SharedKernel.Messaging;
using PrivateAI.SharedKernel.Tables;
using PrivateAI.SharedKernel.Tools;
using PrivateAI.Sources.Connectors.Rest;
using static PrivateAI.UnitTests.Application.Connectors.Rest.FakePeriodFeed;

namespace PrivateAI.UnitTests.Application.Connectors.Rest;

/// <summary>
/// The tools of a system whose data is asked for by period: which period a call is about, what is said about data that is not
/// complete, and how a long period is answered. Today is Sunday 20 December 2026.
/// </summary>
public sealed class OrdersToolboxTests
{
    private const string List = "daftar_pesanan";
    private const string Count = "jumlah_pesanan";
    private const string Help = "bantuan_pesanan";

    private static readonly DateOnly Today = new(2026, 12, 20);

    private readonly FixedTimeProvider _clock = new(new DateTimeOffset(Today, new TimeOnly(12, 0), TimeSpan.Zero));
    private readonly FakePeriodFeed _system = new();
    private RestToolbox? _tools;

    public OrdersToolboxTests()
    {
        _system.Orders.AddRange(
        [
            Order("1", "B-01", "Kardus", "A", new(2026, 12, 2), sent: "15:20"),
            Order("2", "B-02", "Lakban", "B", new(2026, 12, 9), "Tertunda", sent: null, received: null),
            Order("3", "B-01", "Kardus", "A", new(2026, 11, 30)),
        ]);
        _system.Counts.AddRange([FakePeriodFeed.Count("2026-12", "A", "Selesai", 27), FakePeriodFeed.Count("2026-09", "B", "Batal", 3)]);
        _system.Goods.Add(Item("B-01", "Garut", new DateOnly(2020, 1, 5)));
    }

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static RestConnectorDefinition Definition { get; } = OrdersFile.Read();

    private RestToolbox Tools => _tools ??= new RestToolbox(
        Definition, new RestConnection(Definition, _system, TestConnectors.DailyCopies(_clock), new RecordingConnectorCallLog(), _clock), [Definition.SourceId], _clock);

    [Fact]
    public void Only_the_period_is_required_and_it_comes_first()
    {
        Assert.Equal(["dari", "sampai", "barang", "rak", "status", "terlambat", "asal", "urut"], Tools.Tools[0].Parameters.Select(parameter => parameter.Name));
        Assert.Equal(["dari", "sampai", "per", "jenis", "barang", "rak", "status", "terlambat", "asal"], Tools.Tools[1].Parameters.Select(parameter => parameter.Name));
        Assert.All(Tools.Tools.SelectMany(tool => tool.Parameters), parameter => Assert.Equal(parameter.Name is "dari" or "sampai", parameter.Required));
    }

    [Theory]
    [InlineData("2026-12-01", "2026-12-05", "2026-12-01", "2026-12-05")]
    [InlineData("2026-12-05", "2026-12-01", "2026-12-01", "2026-12-05")]
    [InlineData("bulan lalu", null, "2026-11-01", "2026-11-30")]
    [InlineData(null, "minggu lalu", "2026-12-07", "2026-12-13")]
    [InlineData("November 2026", "2026-12-05", "2026-11-01", "2026-12-05")]
    [InlineData("semua pesanan", "kemarin", "2026-12-19", "2026-12-19")]
    public async Task The_period_is_read_from_dates_or_words(string? from, string? to, string first, string last)
    {
        var details = (await RunAsync(List, ("dari", from), ("sampai", to))).Details!;

        Assert.Equal((first, last), (RestFields.Written(details.PeriodFrom!.Value), RestFields.Written(details.PeriodTo!.Value)));
    }

    [Theory]
    [InlineData(null, null, ToolDecisionCode.PeriodMissing, "Give the period: 'dari' and 'sampai' as yyyy-MM-dd")]
    [InlineData("kapan saja", "2026-12-05", ToolDecisionCode.UnreadableValue, "'dari' must be a date written as yyyy-MM-dd")]
    [InlineData("2024-01-01", "2026-12-31", ToolDecisionCode.PeriodTooLong, "From 2024-01-01 to 2026-12-31 is 36 months; ask for at most 24 months. Tell the user so and ask them to narrow the period.")]
    public async Task Without_a_period_that_can_be_answered_nothing_is_asked(string? from, string? to, ToolDecisionCode why, string said)
    {
        var result = await RunAsync(List, ("dari", from), ("sampai", to));

        Assert.False(result.Succeeded);
        Assert.StartsWith(said, result.Content, StringComparison.Ordinal);
        Assert.Contains(why, result.Details!.Decisions.Select(decision => decision.Code));
        Assert.Empty(_system.Asked);
    }

    [Fact]
    public async Task A_period_past_the_last_complete_day_says_so_and_the_answer_too()
    {
        var result = await RunAsync(List, ("dari", "bulan ini"));

        Assert.StartsWith("Orders is complete through 2026-12-19: the days after it are not complete yet, so they are not in the data.", result.Content, StringComparison.Ordinal);
        Assert.Contains("- The data says through which day orders is complete:", Tools.AnswerInstructions(Today, [result]), StringComparison.Ordinal);
    }

    [Fact]
    public async Task Nothing_found_says_whether_there_is_data_at_all()
    {
        Assert.Contains("The warehouse system has no orders from 2026-10-01 to 2026-10-31.", (await RunAsync(List, ("dari", "Oktober 2026"))).Content, StringComparison.Ordinal);
        Assert.Contains(
            "The warehouse system has 1 orders from 2026-12-01 to 2026-12-05, and none matches the question: that is the answer, not missing data.",
            (await RunAsync(List, ("dari", "2026-12-01"), ("sampai", "2026-12-05"), ("rak", "B"))).Content,
            StringComparison.Ordinal);
    }

    [Fact]
    public async Task Only_a_question_about_the_goods_fetches_them()
    {
        await RunAsync(List, ("dari", "2026-12-01"), ("sampai", "2026-12-05"));
        Assert.DoesNotContain(_system.Asked, asked => asked.Path == "api/barang");

        var result = await RunAsync(List, ("dari", "2026-12-01"), ("sampai", "2026-12-05"), ("asal", "Garut"));

        Assert.Equal(1, result.RecordCount);
        Assert.Contains(_system.Asked, asked => asked.Path == "api/barang");
    }

    // --- Tables ---

    /// <summary>The model gets at most 40 rows, the user every one.</summary>
    [Fact]
    public async Task A_list_comes_with_a_table_of_every_row()
    {
        _system.Orders.AddRange(Enumerable.Range(10, 50).Select(number => Order($"{number}", "B-01", "Kardus", "A", new(2026, 12, 3))));

        var result = await RunAsync(List, ("dari", "2026-12-01"), ("sampai", "2026-12-05"));

        Assert.Equal((51, 51), (result.Table!.Rows.Count, result.RecordCount));
        Assert.Equal("1|B-01|Kardus|A|2026-12-02|15:20|16:00|Selesai", string.Join('|', result.Table.Rows[0]));
        Assert.False(result.Table.MayBeSaved);
    }

    [Fact]
    public async Task What_the_file_works_out_can_be_a_column_too()
    {
        var file = OrdersFile.With("\"asksForAll\": [\"semua pesanan\"],", "\"asksForAll\": [\"semua pesanan\"], \"table\": { \"Nomor\": \"nomor\", \"Terlambat\": \"terlambat\", \"Lewat\": \"menit_terlambat\", \"Jam\": \"jam_kirim\" },");

        var table = (await RunAsync(OrdersFile.Read(file), List, ("dari", "2026-12-01"), ("sampai", "2026-12-15"))).Table!;

        Assert.Equal(
            [new("Nomor", TableColumnKind.Text), new("Terlambat", TableColumnKind.Text), new("Lewat", TableColumnKind.Number) { Unit = "menit" }, new("Jam", TableColumnKind.Time)],
            table.Columns);
        Assert.Equal(["1|Ya|20|15:20", "2|||"], table.Rows.Select(row => string.Join('|', row)));
    }

    [Fact]
    public async Task Counts_come_with_a_table_that_may_be_saved_unless_each_row_is_one_of_them()
    {
        var perDay = (await RunAsync(Count, ("dari", "2026-12-01"), ("sampai", "2026-12-15"), ("per", "tanggal"))).Table!;
        Assert.Equal((new TableColumn("Tanggal", TableColumnKind.Moment), true), (perDay.Columns[0], perDay.MayBeSaved));
        Assert.Equal(["2026-12-02|1|50", "2026-12-09|1|50"], perDay.Rows.Select(row => string.Join('|', row)));

        var perItem = (await RunAsync(Count, ("dari", "2026-12-01"), ("sampai", "2026-12-15"), ("per", "barang"), ("hitung", "rata-rata jam kirim"))).Table!;
        Assert.Equal(new TableColumn("Rata-rata jam kirim", TableColumnKind.Time), perItem.Columns[1]);
        Assert.Equal(["Kardus (B-01)|15:20|1", "Lakban (B-02)||1"], perItem.Rows.Select(row => string.Join('|', row)));
        Assert.False(perItem.MayBeSaved);
    }

    [Fact]
    public async Task The_systems_own_counts_are_a_table_of_counts() =>
        Assert.Equal(
            ["A|27|90", "B|3|10"],
            (await RunAsync(Count, ("dari", "2026-09-01"), ("sampai", "2026-12-31"), ("per", "rak"))).Table!.Rows.Select(row => string.Join('|', row)));

    [Fact]
    public async Task Without_rows_there_is_no_table() =>
        Assert.Null((await RunAsync(List, ("dari", "Oktober 2026"))).Table);

    // --- Long periods ---

    [Fact]
    public async Task A_long_period_is_answered_from_the_systems_counts_and_says_so()
    {
        var result = await RunAsync(Count, ("dari", "2026-09-15"), ("sampai", "2026-12-31"), ("per", "bulan"));

        Assert.StartsWith("Counted from the warehouse system's orders per month, shelf and status, for the whole months 2026-09 to 2026-12.", result.Content, StringComparison.Ordinal);
        Assert.Contains("- 2026-12: 27 pesanan (90%); selesai 27", result.Content, StringComparison.Ordinal);
        Assert.Equal((30, 2), (result.RecordCount, result.Details!.RowsRead));
        Assert.Contains(ToolDecisionCode.SummaryUsed, result.Details.Decisions.Select(decision => decision.Code));
    }

    [Theory]
    [InlineData("barang", "Kardus", "barang")]
    [InlineData("hitung", "berapa barang", "jumlah barang")]
    [InlineData("hitung", "rata-rata jam kirim", "jam kirim")]
    [InlineData("hitung", "jumlah terlambat", "terlambat")]
    public async Task What_the_counts_do_not_have_is_refused_with_a_shorter_period(string name, string value, string needs)
    {
        var result = await RunAsync(Count, ("dari", "2026-09-01"), ("sampai", "2026-12-31"), ("per", "rak"), (name, value));

        Assert.False(result.Succeeded);
        Assert.Equal(
            $"From 2026-09-01 to 2026-12-31 is 4 months. For 4 months or more the warehouse system only counts the orders per bulan, rak and status, so {needs} needs " +
            "a period of at most 3 months. Tell the user so and ask them to narrow the period; do not guess.",
            result.Content);
        Assert.Empty(_system.Asked);
    }

    // --- Failures, help and rules ---

    [Fact]
    public async Task When_the_system_cannot_be_asked_the_model_is_told_that_and_nothing_else()
    {
        _system.Down.Add("api/pesanan");

        var result = await RunAsync(List, ("dari", "bulan ini"));

        Assert.False(result.Succeeded);
        Assert.Equal("The warehouse system could not be asked. Tell the user that the orders data is not available right now; do not guess.", result.Content);
    }

    [Fact]
    public async Task What_can_be_asked_is_told_as_a_list_and_not_as_data()
    {
        var help = await RunAsync(Help);

        Assert.Equal(
            """
            The user asked what can be asked about the orders. The list is in <orders_help> below. There is no orders data in it.
            - Answer from this list only.
            <orders_help>
            What can be asked about the orders.
            </orders_help>
            """,
            Tools.AnswerInstructions(Today, [help]));
        Assert.Contains("<orders_data>", Tools.AnswerInstructions(Today, [help, await RunAsync(List, ("dari", "bulan lalu"))]), StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("per=barang;jenis=pie", true, true)]
    [InlineData("per=barang", true, false)]
    [InlineData("per=barang;hitung=rata-rata jam kirim", true, false)] // every heading of groups, not only of counts
    [InlineData("rak=A", false, false)]
    public async Task A_rule_is_only_said_with_what_it_is_about(string asked, bool aboutGroups, bool aboutTheSplit)
    {
        var result = await RunAsync(Count, [("dari", "2026-12-01"), ("sampai", "2026-12-18"), .. asked.Split(';').Select(argument => argument.Split('=')).Select(argument => (argument[0], argument[1]))]);

        var instructions = Tools.AnswerInstructions(Today, [result with { Table = null }]);

        Assert.Equal(aboutGroups, instructions.Contains("- Give every group listed.", StringComparison.Ordinal));
        Assert.Equal(aboutTheSplit, instructions.Contains("- Say that the chart is split by status.", StringComparison.Ordinal));
    }

    // --- One number ---

    [Fact]
    public async Task Only_a_count_has_a_number_to_show_and_not_next_to_a_chart()
    {
        (string, string?)[] december = [("dari", "2026-12-01"), ("sampai", "2026-12-20")];

        Assert.Equal(new KeyNumber("2", "pesanan"), (await RunAsync(Count, december)).KeyNumber);
        Assert.Null((await RunAsync(List, december)).KeyNumber);
        Assert.Null((await RunAsync(Count, [.. december, ("per", "bulan"), ("jenis", "bar")])).KeyNumber);
    }

    // --- Charts ---

    [Theory]
    [InlineData("grafik garis pesanan per minggu Desember 2026", "minggu", "bar", ChartKind.Line)]
    [InlineData("grafik batang berdampingan pesanan per rak Desember 2026", "rak", "bar", ChartKind.GroupedBar)]
    [InlineData("grafik pesanan per minggu Desember 2026", "minggu", "line", ChartKind.Line)] // the user names none: the model chooses
    [InlineData("grafik batang pesanan per minggu Desember 2026", "minggu", null, ChartKind.Bar)] // the model left it out
    public async Task The_chart_is_of_the_kind_the_user_names(string question, string per, string? kind, ChartKind drawn)
    {
        var result = await RunAsync(new AskedQuestion(question, Today), Count, ("dari", "2026-12-01"), ("sampai", "2026-12-20"), ("per", per), ("jenis", kind));

        Assert.Equal(drawn, result.Chart!.Kind);
        Assert.Equal(kind == "line" ? null : EnumCode.Of(drawn), result.Arguments?["jenis"]); // what was run, when it is not what the model wrote
        Assert.Equal(kind != "line", result.Details!.Decisions.Contains(new ToolDecision(ToolDecisionCode.FilledIn, "jenis")));
    }

    /// <summary>
    /// Bars next to or on top of each other are of two things. A small model gives only one of them (measured with llama3.1:8b), and
    /// reads the word for how they stand as a value.
    /// </summary>
    [Theory]
    [InlineData("grafik batang berdampingan status pesanan per rak Desember 2026", "jumlah barang", "Selesai", ChartKind.GroupedBar, "Selesai,Tertunda")]
    [InlineData("grafik pesanan per rak bulan Desember 2026, statusnya bersebelahan", "jumlah selesai", "bersebelahan", ChartKind.GroupedBar, "Selesai,Tertunda")]
    [InlineData("grafik batang bertumpuk pesanan per rak menurut asal Desember 2026", null, null, ChartKind.Bar, "Garut,Tegal")]
    public async Task Bars_of_two_things_are_split_by_the_one_the_question_names(string question, string? measure, string? status, ChartKind drawn, string series)
    {
        _system.Goods.Add(Item("B-02", "Tegal", new DateOnly(2021, 1, 5)));

        var result = await RunAsync(
            new AskedQuestion(question, Today), Count,
            ("dari", "2026-12-01"), ("sampai", "2026-12-20"), ("per", "rak"), ("hitung", measure), ("status", status), ("jenis", "groupedBar"));

        Assert.Equal(drawn, result.Chart!.Kind);
        Assert.Equal(series.Split(','), result.Chart.Series.Select(one => one.Name));
        Assert.Contains(new ToolDecision(ToolDecisionCode.FilledIn, "per"), result.Details!.Decisions);
        Assert.Equal(new[] { measure is null ? null : "hitung", status is null ? null : "status" }.OfType<string>(), result.LeftOut.Order());
    }

    [Theory]
    [InlineData("grafik batang berdampingan jumlah terlambat per rak Desember 2026", "rak", "jumlah terlambat")] // names no second thing
    [InlineData("grafik batang status pesanan per rak Desember 2026", "rak", "jumlah barang")] // says nothing about how they stand
    [InlineData("grafik batang berdampingan status pesanan per rak Desember 2026", "rak, status", null)] // the model gave both
    public async Task What_the_model_chose_to_count_by_is_kept_when_the_question_says_nothing_else(string question, string per, string? measure)
    {
        var result = await RunAsync(
            new AskedQuestion(question, Today), Count, ("dari", "2026-12-01"), ("sampai", "2026-12-20"), ("per", per), ("hitung", measure), ("jenis", "groupedBar"));

        Assert.DoesNotContain(new ToolDecision(ToolDecisionCode.FilledIn, "per"), result.Details!.Decisions);
        Assert.Equal(measure is null ? 2 : 1, result.Chart!.Series.Count);
        Assert.Empty(result.LeftOut);
    }

    [Fact]
    public async Task A_value_of_the_second_thing_that_the_question_names_is_kept()
    {
        var result = await RunAsync(
            new AskedQuestion("grafik batang berdampingan status pesanan per rak yang selesai Desember 2026", Today), Count,
            ("dari", "2026-12-01"), ("sampai", "2026-12-20"), ("per", "rak"), ("status", "selesai"), ("jenis", "groupedBar"));

        Assert.Equal("selesai", result.Arguments!["status"]);
        Assert.Equal(["Selesai"], result.Chart!.Series.Select(one => one.Name));
    }

    [Fact]
    public async Task A_list_and_a_question_without_a_chart_get_none()
    {
        var list = await RunAsync(new AskedQuestion("grafik garis pesanan Desember 2026", Today), List, ("dari", "2026-12-01"), ("sampai", "2026-12-20"));
        var count = await RunAsync(new AskedQuestion("berapa pesanan per minggu Desember 2026?", Today), Count, ("dari", "2026-12-01"), ("sampai", "2026-12-20"), ("per", "minggu"));

        Assert.Equal((null, null), (list.Chart, count.Chart));
        Assert.DoesNotContain("jenis", list.Content, StringComparison.Ordinal);
    }

    private Task<ChatToolResult> RunAsync(string tool, params (string Name, string? Value)[] arguments) =>
        RunAsync(new AskedQuestion("Pesanan apa saja, kecuali yang lain?", Today), tool, arguments);

    private async Task<ChatToolResult> RunAsync(RestConnectorDefinition definition, string tool, params (string Name, string? Value)[] arguments)
    {
        _tools = new RestToolbox(definition, new RestConnection(definition, _system, TestConnectors.DailyCopies(_clock), new RecordingConnectorCallLog(), _clock), [definition.SourceId], _clock);
        return await RunAsync(tool, arguments);
    }

    private Task<ChatToolResult> RunAsync(AskedQuestion question, string tool, params (string Name, string? Value)[] arguments) => Tools.RunAsync(
        new ChatToolCall(tool, arguments.Where(argument => argument.Value is not null).ToDictionary(argument => argument.Name, argument => argument.Value!)), question, Ct);
}
