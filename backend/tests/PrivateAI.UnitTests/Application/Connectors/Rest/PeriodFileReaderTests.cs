using System.Text.Json;
using System.Text.Json.Nodes;
using PrivateAI.SharedKernel.Configuration;
using PrivateAI.Sources.Connectors.Rest;

namespace PrivateAI.UnitTests.Application.Connectors.Rest;

/// <summary>
/// The keys of a connector file for data that is asked for by period: fetched per month, counted by the system for long
/// periods, joined with another list, and with what is worked out from times and dates. <see cref="RestConnectorReaderTests"/>
/// is about the keys every file can have.
/// </summary>
public sealed class PeriodFileReaderTests
{
    [Fact]
    public void Data_can_be_fetched_per_month_and_leave_out_the_day_it_is_fetched_on()
    {
        var data = OrdersFile.Read().Data;

        Assert.Equal(new RestPeriod("tanggal", "mulai", "akhir", SkipsFetchDay: true), data["orders"].Period);
        Assert.Equal(new RestPeriod("bulan", "mulai", "akhir", SkipsFetchDay: false), data["monthly"].Period);
        Assert.Null(data["goods"].Period);
    }

    [Fact]
    public void A_column_can_be_a_time_a_month_a_number_or_one_of_a_few_values()
    {
        var data = OrdersFile.Read().Data;

        Assert.Equal(RestColumnType.Time, Column(data["orders"], "dikirim").Type);
        Assert.Equal((RestColumnType.Month, RestColumnType.Number), (Column(data["monthly"], "bulan").Type, Column(data["monthly"], "jumlah").Type));
        Assert.Equal((RestColumnType.Text, "Selesai, Tertunda, Batal"), (Column(data["orders"], "status").Type, string.Join(", ", Column(data["orders"], "status").OneOf)));
        Assert.Empty(Column(data["orders"], "rak").OneOf);
    }

    [Fact]
    public void The_catalog_says_how_a_period_is_asked_for_and_where_the_rest_comes_from()
    {
        var catalog = OrdersFile.Read().Catalog;

        Assert.Equal(new RestAskedPeriod("tanggal", "dari", "sampai", MaxMonths: 24), catalog.Period);
        Assert.Equal(new RestJoin("goods", "kode"), catalog.Join);
        Assert.Equal("orders", catalog.Subject);
        Assert.Null(catalog.Weight);
    }

    /// <summary>The system's counts are rows of their own, with what the catalog says as far as it is about them.</summary>
    [Fact]
    public void The_counts_for_long_periods_are_a_catalog_of_their_own()
    {
        var rollup = OrdersFile.Read().Catalog.Rollup!;
        var counts = rollup.Catalog;

        Assert.Equal((4, "orders per month, shelf and status", "the orders per bulan, rak and status"), (rollup.FromMonths, rollup.CountedFrom, rollup.OnlyCounts));
        Assert.Equal(("monthly", "jumlah", "order", "orders", "pesanan"), (counts.Data, counts.Weight, counts.Item, counts.Items, counts.Noun));
        Assert.Equal("{bulan} {rak} {status}: {jumlah} pesanan", counts.Identify.Text);
        Assert.Equal("{bulan} {rak} {status}: {jumlah} pesanan", Assert.Single(counts.Line).Text.Text);
        Assert.Equal(["bulan", "rak", "status"], counts.Order);
        Assert.Equal([("rak", "rak"), ("status", "status"), ("bulan", "bulan")], counts.Fields.Select(field => (field.Name, field.Column)));
        Assert.Equal(["selesai", "belum selesai"], counts.Conditions.Select(condition => condition.Label));
        Assert.Equal([new RestGroupDetail("selesai", Lists: false, With: null)], counts.GroupDetail);
        Assert.Equal(["status"], counts.Charts!.NarrowedBy);
        Assert.NotNull(counts.Charts.PieShows);
        Assert.Equal((null, null, null), (counts.ListNote, counts.ItemField, counts.Distinct));
    }

    [Fact]
    public void The_catalog_says_what_is_counted_and_drawn()
    {
        var catalog = OrdersFile.Read().Catalog;

        var distinct = catalog.Distinct!;
        Assert.Equal(("barang", "kode", "{nama} ({kode})", true), (distinct.Noun, distinct.Column, distinct.Name.Text, distinct.PerDayWhenNarrowed));
        Assert.Equal(["jumlah barang", "berapa barang"], distinct.Words);
        Assert.Equal(["selesai", "belum selesai", "terlambat", "tanpa jam terima"], catalog.Conditions.Select(condition => condition.Label));
        Assert.Equal(("status", "belum selesai", "menggantung"), (catalog.Conditions[1].Field, catalog.Conditions[1].Value, Assert.Single(catalog.Conditions[1].Words)));
        var charts = catalog.Charts!;
        Assert.Equal(("status", true), (charts.SplitBy, charts.FoldsSmallSlices));
        Assert.StartsWith("A pie chart of all orders can only", charts.SplitNote, StringComparison.Ordinal);
        Assert.Equal(["status", "terlambat", "tanpa_jam_terima"], charts.NarrowedBy);
        Assert.Equal(new RestPieShows("rak", "selesai", "The pie chart shows the orders that are done per shelf."), charts.PieShows);
        Assert.Equal([new RestGroupDetail("selesai", Lists: false, With: null), new RestGroupDetail("terlambat", Lists: true, "jam_kirim")], catalog.GroupDetail);
    }

    [Fact]
    public void A_part_of_a_line_can_depend_on_the_row_and_follow_another_separator()
    {
        var line = OrdersFile.Read().Catalog.Line;

        Assert.Equal([[], ["terlambat"], ["selesai", "dikirim"]], line.Select(part => part.When));
        Assert.Equal(["; ", ", ", "; "], line.Select(part => part.Separator));
    }

    [Fact]
    public void The_kinds_that_work_out_times_and_days_are_read()
    {
        var fields = OrdersFile.Read().Catalog.Fields.ToDictionary(field => field.Name);

        var late = Assert.IsType<RestAfterField>(fields["terlambat"]);
        Assert.Equal(("dikirim", new TimeOnly(15, 0), new RestOnlyWhere("status", "Selesai")), (late.Column, late.Limit, late.OnlyWhere));
        var notReceived = Assert.IsType<RestMissingField>(fields["tanpa_jam_terima"]);
        Assert.Equal(("diterima", new RestOnlyWhere("status", "Selesai")), (notReceived.Column, notReceived.OnlyWhere));
        Assert.Equal("dikirim", Assert.IsType<RestTimeOfDayField>(fields["jam_kirim"]).Column);
        var minutes = Assert.IsType<RestMinutesPastField>(fields["menit_terlambat"]);
        Assert.Equal(("terlambat", late.Limit, "dikirim", "menit"), (minutes.After.Name, minutes.After.Limit, minutes.Column, minutes.Unit));
        Assert.Equal("Senin", Assert.IsType<RestWeekdayField>(fields["hari"]).Names[0]);
        Assert.IsType<RestWeekOfField>(fields["minggu"]);
        Assert.IsType<RestMonthOfField>(fields["bulan"]);
        Assert.Equal((null, "goods", "goods"), (fields["rak"].From, fields["asal"].From, fields["umur"].From));
    }

    [Fact]
    public void Text_dates_and_categories_can_say_more()
    {
        var fields = OrdersFile.Read().Catalog.Fields.ToDictionary(field => field.Name);

        Assert.Equal("{nama} ({kode})", Assert.IsType<RestTextField>(fields["barang"]).GroupLabel?.Text);
        Assert.True(Assert.IsType<RestDateField>(fields["tanggal"]).PerDay);
        var status = Assert.IsType<RestCategoryField>(fields["status"]);
        Assert.Equal(["yang", "status"], status.DropsPrefix);
        Assert.Equal(["Tertunda", "Batal"], status.Aliases["belum selesai"]);
        Assert.Equal(["semua status"], status.EveryValue);
        Assert.Equal(["Selesai", "Tertunda", "Batal"], status.KnownValues); // the column holds nothing else
        Assert.Empty(Assert.IsType<RestCategoryField>(fields["rak"]).KnownValues);
    }

    [Fact]
    public void The_texts_can_be_about_a_question_what_is_possible_and_follow_ups()
    {
        var definition = OrdersFile.Read();

        var help = definition.Tools.Help.Answer!;
        Assert.Equal(("The user asked what can be asked about the orders", "orders_help"), (help.Asked, help.Tag));
        Assert.Equal("Answer from this list only.", Assert.Single(help.Rules).Text);
        Assert.Equal(
            [RestLineCondition.Always, RestLineCondition.Groups, RestLineCondition.ChartSplit], definition.Texts.Answer.Rules.Select(rule => rule.When));
        var followUp = definition.Texts.FollowUp;
        Assert.Equal(["belum selesai", "selesai", "tertunda", "terlambat"], followUp.Keeps);
        Assert.Equal(("siapa, apa saja", "item number"), (string.Join(", ", followUp.AboutEveryone!.Words), followUp.AboutEveryone.NeverAdds));
    }

    /// <summary>Apart from the words for the data, everything that tells a follow-up from a new question is in the file already.</summary>
    [Fact]
    public void How_its_questions_are_worded_comes_from_the_whole_file()
    {
        var words = OrdersFile.Read().Source.Words;

        Assert.Equal(["pesanan", "order"], words.Data);
        Assert.Equal("semua pesanan", words.Everything);
        Assert.Equal(["siapa", "apa saja"], words.AboutEveryone);
        Assert.Superset(new HashSet<string> { "rak", "status" }, words.Fields.ToHashSet());
        Assert.True(words.NeedsPeriod);
    }

    [Fact]
    public void The_instructions_can_name_dates_around_today() =>
        Assert.Equal(
            "Today is 2026-12-20 (Sunday) of 2026, yesterday was 2026-12-19. Last week: 2026-12-07 to 2026-12-13. " +
            "This month: 2026-12-01 to 2026-12-31, its first week ends on 2026-12-07. Last month: 2026-11-01 to 2026-11-30.",
            OrdersFile.Read().Texts.Instructions.Write(name => RestDates.Write(name, new DateOnly(2026, 12, 20))));

    /// <summary>A plain list works as before: nothing of this is asked of it.</summary>
    [Fact]
    public void A_file_without_these_keys_has_none_of_it()
    {
        var definition = WarehouseFile.Read();

        var catalog = definition.Catalog;
        Assert.Equal((null, null, null, null, null), (catalog.Period, catalog.Join, catalog.Rollup, catalog.Distinct, catalog.Charts));
        Assert.Equal((0, 0, "item"), (catalog.Conditions.Count, catalog.GroupDetail.Count, catalog.Subject));
        Assert.All(catalog.Line, part => Assert.Equal(("; ", 0), (part.Separator, part.When.Count)));
        Assert.Null(definition.Tools.Help.Answer);
        Assert.Equal((0, null), (definition.Texts.FollowUp.Keeps.Count, definition.Texts.FollowUp.AboutEveryone));
        Assert.Equal((0, 0, false), (definition.Source.Words.Data.Count, definition.Source.Words.AboutEveryone.Count, definition.Source.Words.NeedsPeriod));
    }

    // --- Refused ---

    [Theory]
    [InlineData("\"dikirim\": \"time\"", "\"dikirim\": \"jam\"", "data.orders.columns.dikirim")]
    [InlineData("\"jumlah\": \"number\"", "\"jumlah\": { \"type\": \"number\", \"oneOf\": [\"1\"] }", "data.monthly.columns.jumlah")]
    [InlineData("\"asal\": \"text\"", "\"asal\": { \"type\": \"text\", \"oneOf\": [] }", "data.goods.columns.asal")]
    [InlineData("\"asal\": \"text\"", "\"asal\": { \"type\": \"text\", \"oneOf\": [\"Garut\", \" \"] }", "data.goods.columns.asal")]
    [InlineData("\"column\": \"tanggal\", \"fromParameter\"", "\"column\": \"rak\", \"fromParameter\"", "data.orders.period.column")]
    [InlineData("\"column\": \"tanggal\", \"fromParameter\"", "\"column\": \"tgl\", \"fromParameter\"", "data.orders.period.column")]
    [InlineData("\"per\": \"month\", \"skipsFetchDay\"", "\"per\": \"week\", \"skipsFetchDay\"", "data.orders.period.per")]
    [InlineData("\"toParameter\": \"akhir\", \"per\": \"month\", \"skipsFetchDay\"", "\"toParameter\": \"mulai\", \"per\": \"month\", \"skipsFetchDay\"", "data.orders.period.toParameter")]
    [InlineData("\"required\": [\"nomor\", \"kode\", \"nama\", \"rak\", \"tanggal\", \"status\"]", "\"required\": [\"nomor\"]", "data.orders.required")]
    [InlineData("\"per\": \"month\" }", "\"per\": \"month\", \"skipsFetchDay\": true }", "data.monthly.period.skipsFetchDay")]
    public void The_data_of_a_period_is_checked(string original, string replacement, string field) => AssertRefused(original, replacement, field);

    [Theory]
    [InlineData("\"subject\": \"orders\"", "\"subject\": \" \"", "catalog.subject")]
    [InlineData("{terlambat.limit}", "{status.limit}", "catalog.listNote")]
    [InlineData("\"period\": { \"field\": \"tanggal\", \"from\": \"dari\", \"to\": \"sampai\", \"maxMonths\": 24 },", "", "catalog.period")]
    [InlineData("\"period\": { \"field\": \"tanggal\"", "\"period\": { \"field\": \"minggu\"", "catalog.period.field")]
    [InlineData("\"from\": \"dari\"", "\"from\": \"Dari Tanggal\"", "catalog.period.from")]
    [InlineData("\"to\": \"sampai\"", "\"to\": \"dari\"", "catalog.period.to")]
    [InlineData("\"to\": \"sampai\"", "\"to\": \"rak\"", "catalog.period.to")]
    [InlineData("\"to\": \"sampai\"", "\"to\": \"teratas\"", "catalog.period.to")]
    [InlineData("\"maxMonths\": 24", "\"maxMonths\": 0", "catalog.period.maxMonths")]
    [InlineData("\"join\": { \"data\": \"goods\"", "\"join\": { \"data\": \"barang\"", "catalog.join.data")]
    [InlineData("\"join\": { \"data\": \"goods\"", "\"join\": { \"data\": \"orders\"", "catalog.join.data")]
    [InlineData("\"on\": \"kode\"", "\"on\": \"nama\"", "catalog.join.on")]
    [InlineData("\"join\": { \"data\": \"goods\", \"on\": \"kode\" },", "", "catalog.fields.asal.from")]
    [InlineData("\"from\": \"goods\", \"column\": \"asal\"", "\"from\": \"monthly\", \"column\": \"asal\"", "catalog.fields.asal.from")]
    public void What_is_asked_for_and_joined_is_checked(string original, string replacement, string field) => AssertRefused(original, replacement, field);

    [Theory]
    [InlineData("\"fromMonths\": 4", "\"fromMonths\": 1", "catalog.rollup.fromMonths")]
    [InlineData("\"fromMonths\": 4", "\"fromMonths\": 25", "catalog.rollup.fromMonths")]
    [InlineData("\"data\": \"monthly\"", "\"data\": \"goods\"", "catalog.rollup.data")]
    [InlineData("\"weight\": \"jumlah\"", "\"weight\": \"rak\"", "catalog.rollup.weight")]
    [InlineData("\"status\", \"jumlah\"]", "\"status\"]", "catalog.rollup.weight")]
    [InlineData("\"item\": \"order\",\n      \"items\"", "\"items\"", "catalog.rollup.item")]
    [InlineData("{jumlah} pesanan", "{nomor} pesanan", "catalog.rollup.identify")]
    [InlineData("\"order\": [\"bulan\", \"rak\", \"status\"]", "\"order\": [\"nomor\"]", "catalog.rollup.order")]
    [InlineData("\"countedFrom\": \"orders per month, shelf and status\"", "\"countedFrom\": \"\"", "catalog.rollup.countedFrom")]
    [InlineData("\"onlyCounts\": \"the orders per bulan, rak and status\"", "\"onlyCounts\": \"\"", "catalog.rollup.onlyCounts")]
    [InlineData("\"bulan\": \"bulan\" }", "\"bulan\": \"bulan\", \"gudang\": \"rak\" }", "catalog.rollup.fields.gudang")]
    [InlineData("\"bulan\": \"bulan\" }", "\"bulan\": \"tahun\" }", "catalog.rollup.fields.bulan")]
    [InlineData("\"bulan\": \"bulan\" }", "\"bulan\": \"rak\" }", "catalog.rollup.fields.bulan")]
    [InlineData("\"bulan\": \"bulan\" }", "\"bulan\": \"bulan\", \"terlambat\": \"status\" }", "catalog.rollup.fields.terlambat")]
    public void The_counts_for_long_periods_are_checked(string original, string replacement, string field) => AssertRefused(original, replacement, field);

    [Theory]
    [InlineData("\"noun\": \"barang\", ", "", "catalog.distinct.noun")]
    [InlineData("\"noun\": \"barang\", \"column\": \"kode\"", "\"noun\": \"barang\", \"column\": \"tanggal\"", "catalog.distinct.column")]
    [InlineData("\"words\": [\"jumlah barang\", \"berapa barang\"]", "\"words\": []", "catalog.distinct.words")]
    [InlineData("\"selesai\": { \"field\": \"status\"", "\"selesai\": { \"field\": \"keadaan\"", "catalog.conditions.selesai.field")]
    [InlineData("\"selesai\": { \"field\": \"status\"", "\"selesai\": { \"field\": \"jam_kirim\"", "catalog.conditions.selesai.field")]
    [InlineData("\"field\": \"status\", \"value\": \"Selesai\"", "\"field\": \"status\", \"value\": \"Hilang\"", "catalog.conditions.selesai.value")]
    [InlineData("\"field\": \"terlambat\", \"value\": \"ya\"", "\"field\": \"terlambat\", \"value\": \"betul\"", "catalog.conditions.terlambat.value")]
    [InlineData("\"words\": [\"menggantung\"]", "\"words\": [\"beres\"]", "catalog.conditions.belum selesai.words")]
    [InlineData("\"splitBy\": \"status\"", "\"splitBy\": \"tanggal\"", "catalog.charts.splitBy")]
    [InlineData("\"splitNote\": \"A pie chart of all orders can only be split by status or by shelf, so the split by status was drawn.\",", "", "catalog.charts.splitNote")]
    [InlineData("\"narrowedBy\": [\"status\", ", "\"narrowedBy\": [\"keadaan\", ", "catalog.charts.narrowedBy")]
    [InlineData("\"pieShows\": { \"per\": \"rak\"", "\"pieShows\": { \"per\": \"gudang\"", "catalog.charts.pieShows.per")]
    [InlineData("\"counts\": \"selesai\"", "\"counts\": \"hilang\"", "catalog.charts.pieShows.counts")]
    [InlineData(", \"note\": \"The pie chart shows the orders that are done per shelf.\"", "", "catalog.charts.pieShows.note")]
    [InlineData("{ \"condition\": \"selesai\" }", "{ \"condition\": \"hilang\" }", "catalog.groupDetail")]
    [InlineData("\"lists\": true, \"with\": \"jam_kirim\"", "\"lists\": true, \"with\": \"rak\"", "catalog.groupDetail")]
    [InlineData("\"lists\": true, \"with\": \"jam_kirim\"", "\"with\": \"jam_kirim\"", "catalog.groupDetail")]
    [InlineData("\"when\": [\"terlambat\"]", "\"when\": [\"hilang\"]", "catalog.line")]
    [InlineData("\"separator\": \", \"", "\"separator\": \"\"", "catalog.line")]
    public void What_is_counted_and_drawn_is_checked(string original, string replacement, string field) => AssertRefused(original, replacement, field);

    [Theory]
    [InlineData("\"limit\": \"15:00\"", "\"limit\": \"jam 3\"", "catalog.fields.terlambat.limit")]
    [InlineData("\"label\": \"terlambat\", \"column\": \"dikirim\"", "\"label\": \"terlambat\", \"column\": \"tanggal\"", "catalog.fields.terlambat.column")]
    [InlineData("\"limit\": \"15:00\", \"onlyWhere\": { \"status\": \"Selesai\" }", "\"limit\": \"15:00\", \"onlyWhere\": { \"status\": \"Hilang\" }", "catalog.fields.terlambat.onlyWhere")]
    [InlineData("\"limit\": \"15:00\", \"onlyWhere\": { \"status\": \"Selesai\" }", "\"limit\": \"15:00\", \"onlyWhere\": { \"status\": \"Selesai\", \"rak\": \"A\" }", "catalog.fields.terlambat.onlyWhere")]
    [InlineData("\"limit\": \"15:00\", \"onlyWhere\": { \"status\": \"Selesai\" }", "\"limit\": \"15:00\", \"onlyWhere\": { \"tanggal\": \"2026-12-01\" }", "catalog.fields.terlambat.onlyWhere")]
    [InlineData("\"flag\": \"terlambat\"", "\"flag\": \"tanpa_jam_terima\"", "catalog.fields.menit_terlambat.flag")]
    [InlineData("\"unit\": \"menit\"", "\"unit\": \"\"", "catalog.fields.menit_terlambat.unit")]
    [InlineData("\"Jumat\", \"Sabtu\", \"Minggu\"]", "\"Jumat\"]", "catalog.fields.hari.names")]
    [InlineData("\"kind\": \"weekOf\", \"label\": \"minggu\", \"column\": \"tanggal\"", "\"kind\": \"weekOf\", \"label\": \"minggu\", \"column\": \"dikirim\"", "catalog.fields.minggu.column")]
    [InlineData("\"kind\": \"timeOfDay\", ", "\"kind\": \"timeOfDay\", \"unit\": \"menit\", ", "catalog.fields.jam_kirim.unit")]
    [InlineData("\"codeColumn\": \"kode\", \"several\"", "\"several\"", "catalog.fields.barang.groupLabel")]
    [InlineData("\"groupLabel\": \"{nama} ({kode})\"", "\"groupLabel\": \"{nama} ({asal})\"", "catalog.fields.barang.groupLabel")]
    [InlineData("\"beres\": [\"Selesai\"]", "\"beres\": [\"Hilang\"]", "catalog.fields.status.aliases.beres")]
    [InlineData("\"beres\": [\"Selesai\"]", "\"beres\": []", "catalog.fields.status.aliases.beres")]
    [InlineData("\"dropsPrefix\": [\"yang\", \"status\"]", "\"dropsPrefix\": [\"yang\", \"\"]", "catalog.fields.status.dropsPrefix")]
    public void A_field_that_works_out_a_time_or_a_day_is_checked(string original, string replacement, string field) => AssertRefused(original, replacement, field);

    [Theory]
    [InlineData("\"tag\": \"orders_help\"", "\"tag\": \"orders help\"", "tools.help.answer.tag")]
    [InlineData("\"asked\": \"The user asked what can be asked about the orders\", ", "", "tools.help.answer.asked")]
    [InlineData("\"when\": \"chartSplit\"", "\"when\": \"split\"", "texts.answer.rules")]
    [InlineData("\"keeps\": [\"belum selesai\", ", "\"keeps\": [\"\", ", "texts.followUp.keeps")]
    [InlineData("\"words\": [\"siapa\", \"apa saja\"]", "\"words\": []", "texts.followUp.aboutEveryone.words")]
    [InlineData(", \"neverAdds\": \"item number\"", "", "texts.followUp.aboutEveryone.neverAdds")]
    public void The_texts_for_a_period_are_checked(string original, string replacement, string field) => AssertRefused(original, replacement, field);

    /// <summary>The rule would never be said, or the chart would not be split: both keys belong together.</summary>
    [Fact]
    public void A_rule_about_a_split_chart_needs_charts_that_are_split()
    {
        var charts = OrdersFile.Complete[OrdersFile.Complete.IndexOf("\"charts\": {", StringComparison.Ordinal)..OrdersFile.Complete.IndexOf("\"groupDetail\"", StringComparison.Ordinal)];

        Named(Refused(OrdersFile.With(charts, string.Empty).Replace(", \"perDayWhenNarrowed\": true", string.Empty, StringComparison.Ordinal)), "texts.answer.rules");
    }

    [Fact]
    public void A_mistake_is_named_with_the_file_and_the_line()
    {
        var problem = Assert.Single(Refused(OrdersFile.With("\"maxMonths\": 24", "\"maxMonths\": 0")));

        Assert.Equal(OrdersFile.Name, problem.File);
        Assert.Equal(OrdersFile.Complete[..OrdersFile.Complete.IndexOf("\"maxMonths\"", StringComparison.Ordinal)].Count(character => character == '\n') + 1, problem.Line);
    }

    [Fact]
    public void Any_value_can_be_missing_without_the_reader_failing() => EveryValueMissing.NeverFailsTheReader(OrdersFile.Complete, json => OrdersFile.Read(json), atLeast: 250);

    private static RestColumn Column(RestData data, string name) => data.Columns.Single(column => column.Name == name);

    private static void Named(IReadOnlyList<ConfigurationProblem> problems, string field) =>
        Assert.Single(problems, problem => problem.Message.StartsWith($"'{field}' ", StringComparison.Ordinal));

    private static void AssertRefused(string original, string replacement, string field) => Named(Refused(OrdersFile.With(original, replacement)), field);

    private static IReadOnlyList<ConfigurationProblem> Refused(string json) =>
        Assert.Throws<InvalidConfigurationException>(() => OrdersFile.Read(json)).Problems;
}

/// <summary>Reads a complete file again and again, each time with another value left out or null.</summary>
internal static class EveryValueMissing
{
    private static readonly JsonDocumentOptions Options = new() { CommentHandling = JsonCommentHandling.Skip, AllowTrailingCommas = true };

    /// <summary>Whatever is missing, the file is read or refused with a reason; the reader itself never fails.</summary>
    public static void NeverFailsTheReader(string complete, Action<string> read, int atLeast)
    {
        var paths = Paths(JsonNode.Parse(complete, documentOptions: Options)!).ToList();
        var failures = new List<string>();
        foreach (var path in paths)
        {
            foreach (var isLeftOut in new[] { true, false })
            {
                var file = JsonNode.Parse(complete, documentOptions: Options)!;
                Remove(file, path, isLeftOut);
                try
                {
                    read(file.ToJsonString());
                }
                catch (InvalidConfigurationException)
                {
                    // Refused with a reason, which is what the other tests look at.
                }
                catch (Exception exception)
                {
                    failures.Add($"{string.Join('.', path)} {(isLeftOut ? "left out" : "null")}: {exception.GetType().Name}");
                }
            }
        }

        Assert.True(paths.Count > atLeast, "The complete file has more values than this.");
        Assert.Empty(failures);
    }

    private static IEnumerable<object[]> Paths(JsonNode? node) => node switch
    {
        JsonObject values => values.SelectMany(value => Paths(value.Value).Prepend([]).Select(path => (object[])[value.Key, .. path])),
        JsonArray items => items.SelectMany((item, index) => Paths(item).Prepend([]).Select(path => (object[])[index, .. path])),
        _ => [],
    };

    private static void Remove(JsonNode file, object[] path, bool isLeftOut)
    {
        var parent = path[..^1].Aggregate(file, (node, step) => step is int index ? node[index]! : node[(string)step]!);
        switch (path[^1], isLeftOut)
        {
            case (int index, true):
                parent.AsArray().RemoveAt(index);
                break;
            case (int index, false):
                parent[index] = null;
                break;
            case (string key, true):
                parent.AsObject().Remove(key);
                break;
            case (string key, false):
                parent[key] = null;
                break;
        }
    }
}
