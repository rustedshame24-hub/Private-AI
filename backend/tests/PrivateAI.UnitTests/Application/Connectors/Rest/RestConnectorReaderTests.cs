using PrivateAI.SharedKernel.Chat;
using PrivateAI.SharedKernel.Configuration;
using PrivateAI.SharedKernel.Tables;
using PrivateAI.Sources.Connectors;
using PrivateAI.Sources.Connectors.Rest;

namespace PrivateAI.UnitTests.Application.Connectors.Rest;

/// <summary>
/// The file of a system that only has a REST API: where its data is, what can be asked about it, and what the model is
/// told. A mistake stops the start with a message that names the file, the line and the key.
/// </summary>
public sealed class RestConnectorReaderTests
{
    private static readonly SourceId Orders = new("pesanan");

    [Fact]
    public void The_address_the_key_and_what_happens_on_a_failure_are_read()
    {
        var definition = WarehouseFile.Read();

        Assert.Equal("gudang", definition.Id);
        Assert.Equal(new Uri("http://localhost:5096/"), definition.Url);
        Assert.Equal(TimeSpan.FromSeconds(15), definition.Timeout);
        Assert.Equal(new ConnectorFailurePolicy(2, 5, TimeSpan.FromSeconds(60)), definition.FailurePolicy);
        Assert.Equal("X-Api-Key", definition.ApiKeyHeader);
        Assert.Equal("barang di rak A?", Assert.Single(definition.TestQuestions).Question);
    }

    [Fact]
    public void The_source_is_read_with_its_lines_for_the_picker()
    {
        var source = WarehouseFile.Read().Source;

        Assert.Equal(("gudang", "Gudang", "sistem gudang", "barang", 25), (source.Id, source.Label, source.System, source.Name, source.Order));
        Assert.Equal("Barang di gudang.", source.About);
        Assert.Equal(["barang apa saja di rak A?", "berapa barang per rak?"], source.Examples);
        Assert.Equal((60, "previous answer source barang, \"yang di rak B saja\" -> barang"), Said(Assert.Single(source.ExampleLines)));
        var rule = Assert.Single(source.Rules);
        Assert.Equal((30, "How many goods there are is barang; how many were sold is pesanan."), Said(rule));
        Assert.Equal([Orders], rule.AlsoNames);
        Assert.Equal(new SourceCapability(35, "Goods (barang): name, shelf and age.", "goods"), source.Capability);
    }

    [Fact]
    public void The_data_is_read_with_its_columns_and_pages()
    {
        var data = Assert.Single(WarehouseFile.Read().Data);

        Assert.Equal("barang", data.Key);
        Assert.Equal(("api/barang", "items"), (data.Value.Path, data.Value.Rows));
        Assert.Equal(new RestPaging("page", "pageSize", 50), data.Value.Paging);
        Assert.Equal(["kode", "nama", "rak", "catatan", "tglBeli"], data.Value.Columns.Select(column => column.Name));
        Assert.Equal(["tglBeli"], data.Value.Columns.Where(column => column.Type == RestColumnType.Date).Select(column => column.Name));
        Assert.Equal(["kode", "nama"], data.Value.Columns.Where(column => column.IsRequired).Select(column => column.Name));
    }

    [Fact]
    public void The_catalog_says_what_the_rows_are_and_how_one_is_written()
    {
        var catalog = WarehouseFile.Read().Catalog;

        Assert.Equal(("barang", "barang", "item", "items", "the warehouse system"), (catalog.Data, catalog.Noun, catalog.Item, catalog.Items, catalog.System));
        Assert.Equal("(kode is the item's number)", catalog.ListNote);
        Assert.Equal(["nama", "kode"], catalog.Identify.Names);
        Assert.Equal(["kode"], catalog.Order);
        Assert.Equal("tidak tercatat", catalog.Missing);
        Assert.Equal([null, "dibeli {tglBeli}"], catalog.Line.Select(part => part.Else?.Text));
        Assert.Equal(["umur", "tglBeli"], catalog.Line[1].Text.Names);
        Assert.Equal(new RestLimits(20, 40, 75), catalog.Limits);
        Assert.Equal(["semua barang", "barang"], catalog.AsksForAll);
        Assert.Equal("barang", catalog.ItemField);
    }

    [Fact]
    public void The_columns_of_a_table_are_named_by_the_file_and_know_what_they_hold() =>
        Assert.Equal(
            [
                new(new TableColumn("Kode", TableColumnKind.Text), "kode", IsField: false),
                new(new TableColumn("Nama barang", TableColumnKind.Text), "nama", IsField: false),
                new(new TableColumn("Umur", TableColumnKind.Number) { Unit = "tahun" }, "umur", IsField: true),
                new(new TableColumn("Dibeli", TableColumnKind.Date), "tglBeli", IsField: false),
                new(new TableColumn("Tahun", TableColumnKind.Number), "tahun_beli", IsField: true),
            ],
            WarehouseFile.Read().Catalog.Table);

    /// <summary>A file that says nothing about it still gives a table that is complete.</summary>
    [Fact]
    public void Without_them_every_column_of_the_data_is_shown_by_its_own_name() =>
        Assert.Equal(
            ["nomor Text", "kode Text", "nama Text", "rak Text", "tanggal Date", "dikirim Time", "diterima Time", "status Text"],
            OrdersFile.Read().Catalog.Table.Select(shown => $"{shown.Column.Name} {shown.Column.Kind}"));

    [Theory]
    [InlineData("\"Umur\": \"umur\"", "\"Umur\": \"usia\"", "has 'Umur' with 'usia', which a row does not have. There is: kode, nama, rak, catatan, tglBeli, umur, tahun_beli.")]
    [InlineData("\"Umur\": \"umur\"", "\"Umur\": \"ulang_tahun_beli\"", "has 'Umur' with 'ulang_tahun_beli'")]
    [InlineData("\"Umur\": \"umur\"", "\" \": \"umur\"", "has a column without a title or a value")]
    [InlineData("\"Umur\": \"umur\"", "\"Umur\": null", "has a column without a title or a value")]
    [InlineData("{ \"Kode\": \"kode\", \" Nama barang \": \"nama\", \"Umur\": \"umur\", \"Dibeli\": \"tglBeli\", \"Tahun\": \"tahun_beli\" }", "{}", "must name at least one column")]
    public void A_column_of_a_table_must_be_something_a_row_has(string original, string replacement, string said)
    {
        var problem = Assert.Single(Assert.Throws<InvalidConfigurationException>(() => WarehouseFile.Read(WarehouseFile.With(original, replacement))).Problems);

        Assert.Contains("catalog.table", problem.Message, StringComparison.Ordinal);
        Assert.Contains(said, problem.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void Every_kind_of_field_is_read_in_the_order_of_the_file()
    {
        var fields = WarehouseFile.Read().Catalog.Fields;

        Assert.Equal(["barang", "rak", "catatan", "umur", "tahun_beli", "tanggal_beli", "ulang_tahun_beli"], fields.Select(field => field.Name));
        var item = Assert.IsType<RestTextField>(fields[0]);
        Assert.Equal(("barang", "nama", "kode", true), (item.Label, item.Column, item.CodeColumn, item.Several));
        Assert.Equal(["nama barang", "produk"], item.Words);
        Assert.Equal(["data", "daftar"], item.IgnoresAny);
        Assert.Empty(item.IgnoresOnly);
        Assert.Equal("Item number or name, exactly as the user wrote it.", item.Description);
        var shelf = Assert.IsType<RestCategoryField>(fields[1]);
        Assert.Equal(["A", "B"], shelf.Ladder);
        Assert.Equal(["rak"], shelf.DropsPrefix);
        var note = Assert.IsType<RestTextField>(fields[2]);
        Assert.Equal(["data", "daftar", "pesanan"], note.IgnoresOnly);
        Assert.Null(note.Description);
        var age = Assert.IsType<RestYearsSinceField>(fields[3]);
        Assert.Equal(("tahun", 5, 0), (age.Unit, age.GroupSize, age.FirstGroup));
        Assert.Equal("whole years on {today}", age.Explain?.Text);
        Assert.Equal(["tertua", "termuda"], age.Superlatives);
        Assert.IsType<RestYearOfField>(fields[4]);
        Assert.IsType<RestDateField>(fields[5]);
        Assert.Equal("ke-{years}", Assert.IsType<RestAnniversaryField>(fields[6]).Turns.Text);
    }

    [Fact]
    public void The_tools_are_read_with_what_the_model_is_told_about_their_arguments()
    {
        var tools = WarehouseFile.Read().Tools;

        Assert.Equal(("daftar_barang", "List the goods."), (tools.List.Name, tools.List.Description));
        Assert.Equal(["urut", "teratas"], tools.List.Arguments.Keys);
        Assert.Equal(("jumlah_barang", "What to count by: rak or umur."), (tools.Count.Name, tools.Count.Arguments["per"]));
        Assert.Equal(("bantuan_barang", WarehouseFile.Help), (tools.Help.Name, tools.Help.Text));
        Assert.Equal([Orders], Assert.Single(tools.Help.Lines).OnlyWith);
    }

    [Fact]
    public void The_texts_for_the_model_come_from_the_file_and_the_prompt_files()
    {
        var texts = WarehouseFile.Read().Texts;

        Assert.Equal(WarehouseFile.Instructions, texts.Instructions.Text);
        Assert.Equal(("The warehouse system was asked for its goods to answer the user's question", "goods_data"), (texts.Answer.Asked, texts.Answer.Tag));
        Assert.Equal(
            [RestLineCondition.Always, RestLineCondition.Always, RestLineCondition.Always, RestLineCondition.List, RestLineCondition.Count],
            texts.Answer.Rules.Select(rule => rule.When));
        Assert.Equal([Orders], texts.Answer.Rules[1].OnlyWith);
        Assert.Equal([Orders], texts.Answer.Rules[2].OnlyWithout);
        Assert.Equal(("the goods in the warehouse", "goods"), (texts.FollowUp.About, texts.FollowUp.Topic));
        Assert.Equal(["Keep the shelf."], texts.FollowUp.Rules);
        Assert.Single(texts.FollowUp.Examples);
    }

    [Fact]
    public void What_a_simple_system_does_not_need_may_be_left_out()
    {
        var definition = WarehouseFile.Read("""
            {
              "id": "gudang", "type": "rest", "url": "http://localhost:5096/",
              "source": { "label": "Gudang", "description": "Goods." },
              "data": { "barang": { "path": "api/barang", "columns": { "nama": "text" } } },
              "catalog": {
                "data": "barang", "noun": "barang", "item": "item", "items": "items", "system": "the warehouse system",
                "name": "{nama}", "identify": "{nama}", "order": ["nama"], "missing": "tidak tercatat", "line": [{ "text": "{nama}" }],
                "limits": { "rows": 20, "chartCategories": 40, "tokensPerRow": 20 },
                "fields": { "nama": { "kind": "text", "label": "nama", "column": "nama" } }
              },
              "tools": {
                "list": { "name": "daftar_barang", "description": "List the goods." },
                "count": { "name": "jumlah_barang", "description": "Count the goods.", "arguments": { "per": "What to count by." } },
                "help": { "name": "bantuan_barang", "description": "Help.", "text": "prompts/gudang-help.md" }
              },
              "texts": {
                "instructions": "prompts/gudang-instructions.md",
                "answer": { "asked": "The system was asked", "tag": "goods", "rules": [] },
                "followUp": { "about": "the goods", "topic": "goods" }
              }
            }
            """);

        Assert.Null(definition.ApiKeyHeader);
        Assert.Equal(TimeSpan.FromSeconds(10), definition.Timeout);
        Assert.Equal(ConnectorFailurePolicy.Default, definition.FailurePolicy);
        Assert.Equal(("Gudang", "gudang", 40), (definition.Source.System, definition.Source.Name, definition.Source.Order));
        Assert.Null(definition.Source.Capability);
        Assert.Equal((null, null), (definition.Data["barang"].Rows, definition.Data["barang"].Paging));
        Assert.Empty(definition.TestQuestions);
    }

    // --- Refused: the file as a whole ---

    [Fact]
    public void Every_problem_is_named_at_once_with_the_file_and_the_line()
    {
        var problems = Refused(WarehouseFile.With("\"unit\": \"tahun\", ", string.Empty)
            .Replace("\"label\": \"Gudang\",", string.Empty, StringComparison.Ordinal)
            .Replace("\"dropsPrefix\": [\"rak\"],", "\"dropsPrefix\": [\" \"],", StringComparison.Ordinal));

        Assert.Equal(3, problems.Count);
        Assert.All(problems, problem => Assert.Equal(WarehouseFile.Name, problem.File));
        Assert.Equal(LineOf("\"source\": {"), Named(problems, "source.label").Line);
        Assert.Equal(LineOf("\"dropsPrefix\""), Named(problems, "catalog.fields.rak.dropsPrefix").Line);
        Assert.Equal(LineOf("\"umur\": {"), Named(problems, "catalog.fields.umur.unit").Line);
    }

    [Theory]
    [InlineData("\"catalog\": {", "\"katalog\": {", "katalog")]
    [InlineData("\"kind\": \"yearOf\", ", "\"kind\": \"yearOf\", \"formula\": \"a+b\", ", "formula")]
    public void A_key_that_does_not_exist_is_refused(string original, string replacement, string named) =>
        Assert.Contains($"{named}' is not a field of this file", Assert.Single(Refused(WarehouseFile.With(original, replacement))).Message, StringComparison.Ordinal);

    [Theory]
    [InlineData("\"id\": \"gudang\"", "\"id\": \"Gudang Besar\"", "id")]
    [InlineData("\"type\": \"rest\"", "\"type\": \"mcp\"", "type")]
    [InlineData("\"url\": \"http://localhost:5096/\"", "\"url\": \"localhost:5096\"", "url")]
    [InlineData("\"timeoutSeconds\": 15", "\"timeoutSeconds\": 600", "timeoutSeconds")]
    [InlineData("\"retries\": 2", "\"retries\": 9", "retries")]
    [InlineData("\"type\": \"apiKey\"", "\"type\": \"oauth2\"", "auth.type")]
    [InlineData("\"header\": \"X-Api-Key\"", "\"header\": \"X Api Key\"", "auth.header")]
    [InlineData("\"system\": \"sistem gudang\"", "\"system\": \" \"", "source.system")]
    [InlineData("\"name\": \"barang\"", "\"name\": \"barang gudang\"", "source.name")]
    [InlineData("\"name\": \"barang\"", "\"name\": \"barang\", \"dataName\": \" \"", "source.dataName")]
    [InlineData("\"name\": \"barang\"", "\"name\": \"barang\", \"dataWords\": [\"barang\", \"\"]", "source.dataWords")]
    [InlineData("\"name\": \"barang\"", "\"name\": \"barang\", \"everything\": \"\"", "source.everything")]
    [InlineData("\"order\": 25", "\"order\": 0", "source.order")]
    [InlineData("is pesanan.\", \"onlyWith\": [\"pesanan\"]", "is pesanan.\", \"onlyWith\": [\"Pesanan Baru\"]", "source.rules")]
    [InlineData("\"text\": \"Goods (barang): name, shelf and age.\", ", "", "source.capability.text")]
    [InlineData("\"tool\": \"daftar_barang\"", "\"tool\": \"daftar\"", "testQuestions")]
    public void The_connection_and_the_source_are_checked(string original, string replacement, string field) =>
        AssertRefused(original, replacement, field);

    // --- Refused: the data ---

    [Theory]
    [InlineData("\"path\": \"api/barang\"", "\"path\": \"http://elsewhere/api\"", "data.barang.path")]
    [InlineData("\"path\": \"api/barang\"", "\"path\": \"api/../admin\"", "data.barang.path")]
    [InlineData("\"path\": \"api/barang\"", "\"path\": \"api/barang?page=1\"", "data.barang.path")]
    [InlineData("\"rows\": \"items\"", "\"rows\": \" \"", "data.barang.rows")]
    [InlineData("\"rowsPerPage\": 50", "\"rowsPerPage\": 0", "data.barang.paging.rowsPerPage")]
    [InlineData("\"sizeParameter\": \"pageSize\"", "\"sizeParameter\": \"page\"", "data.barang.paging.sizeParameter")]
    [InlineData("\"tglBeli\": \"date\"", "\"tglBeli\": \"tanggal\"", "data.barang.columns.tglBeli")]
    [InlineData("\"required\": [\"kode\", \"nama\"]", "\"required\": [\"kode\", \"harga\"]", "data.barang.required")]
    [InlineData("\"data\": \"barang\"", "\"data\": \"pesanan\"", "catalog.data")]
    public void The_data_is_checked(string original, string replacement, string field) => AssertRefused(original, replacement, field);

    [Fact]
    public void Data_nothing_uses_is_refused() =>
        AssertRefused("\"data\": {", "\"data\": { \"pesanan\": { \"path\": \"api/pesanan\", \"columns\": { \"nomor\": \"text\" } },", "data.pesanan");

    // --- Refused: the catalog ---

    [Theory]
    [InlineData("\"noun\": \"barang\",", "", "catalog.noun")]
    [InlineData("\"identify\": \"{nama}, kode {kode}\"", "\"identify\": \"{nama}, kode {nomor}\"", "catalog.identify")]
    [InlineData("\"identify\": \"{nama}, kode {kode}\"", "\"identify\": \"{nama, kode\"", "catalog.identify")]
    [InlineData("\"identify\": \"{nama}, kode {kode}\"", "\"identify\": \"{nama}, umur {umur}\"", "catalog.identify")] // it depends on the day
    [InlineData("\"else\": \"dibeli {tglBeli}\"", "\"else\": \"dibeli {tanggal}\"", "catalog.line")]
    [InlineData("\"order\": [\"kode\"]", "\"order\": [\"nomor\"]", "catalog.order")]
    [InlineData("\"order\": [\"kode\"]", "\"order\": []", "catalog.order")]
    [InlineData("\"rows\": 20", "\"rows\": 0", "catalog.limits.rows")]
    [InlineData(", \"tokensPerRow\": 75", "", "catalog.limits.tokensPerRow")]
    [InlineData("\"itemField\": \"barang\"", "\"itemField\": \"produk\"", "catalog.itemField")]
    [InlineData("\"other\": [\"pesanan\"]", "\"other\": []", "catalog.wordLists.other")]
    [InlineData("\"other\": [\"pesanan\"]", "\"other\": [\"pesanan\"], \"spare\": [\"x\"]", "catalog.wordLists.spare")]
    [InlineData("\"asksForAll\": [\"semua barang\", \"barang\"]", "\"asksForAll\": [\" \"]", "catalog.asksForAll")]
    public void The_catalog_is_checked(string original, string replacement, string field) => AssertRefused(original, replacement, field);

    [Theory]
    [InlineData("\"kind\": \"yearOf\", ", "", "catalog.fields.tahun_beli.kind")]
    [InlineData("\"kind\": \"yearOf\"", "\"kind\": \"umur\"", "catalog.fields.tahun_beli.kind")]
    [InlineData("\"label\": \"tahun beli\", ", "", "catalog.fields.tahun_beli.label")]
    [InlineData("\"label\": \"tahun beli\", \"column\": \"tglBeli\"", "\"label\": \"tahun beli\"", "catalog.fields.tahun_beli.column")]
    [InlineData("\"label\": \"tahun beli\", \"column\": \"tglBeli\"", "\"label\": \"tahun beli\", \"column\": \"nama\"", "catalog.fields.tahun_beli.column")]
    [InlineData("\"label\": \"rak\", \"column\": \"rak\"", "\"label\": \"rak\", \"column\": \"tglBeli\"", "catalog.fields.rak.column")]
    [InlineData("\"codeColumn\": \"kode\"", "\"codeColumn\": \"nomor\"", "catalog.fields.barang.codeColumn")]
    [InlineData("\"ignoresAny\": [\"request\"]", "\"ignoresAny\": [\"permintaan\"]", "catalog.fields.barang.ignoresAny")]
    [InlineData("\"groupSize\": 5", "\"groupSize\": 0", "catalog.fields.umur.groupSize")]
    [InlineData("whole years on {today}", "whole years on {hari}", "catalog.fields.umur.explain")]
    [InlineData("\"turns\": \"ke-{years}\"", "\"turns\": \"ke-5\"", "catalog.fields.ulang_tahun_beli.turns")]
    [InlineData("\"tahun_beli\": {", "\"Tahun Beli\": {", "catalog.fields.Tahun Beli")]
    public void A_field_is_checked(string original, string replacement, string field) => AssertRefused(original, replacement, field);

    /// <summary>It would be ignored, and whoever wrote it would think it works.</summary>
    [Theory]
    [InlineData("\"kind\": \"yearOf\"", "\"kind\": \"yearOf\", \"unit\": \"tahun\"", "catalog.fields.tahun_beli.unit")]
    [InlineData("\"kind\": \"date\"", "\"kind\": \"date\", \"ladder\": [\"A\"]", "catalog.fields.tanggal_beli.ladder")]
    [InlineData("\"kind\": \"category\"", "\"kind\": \"category\", \"several\": true", "catalog.fields.rak.several")]
    public void A_key_of_another_kind_of_field_is_refused(string original, string replacement, string field) =>
        AssertRefused(original, replacement, field);

    /// <summary>The model's argument would be read as the other one.</summary>
    [Theory]
    [InlineData("\"words\": [\"lokasi\"]", "\"words\": [\"usia\"]", "catalog.fields.umur.words")]
    [InlineData("\"words\": [\"lokasi\"]", "\"words\": [\"tahun beli\"]", "catalog.fields.tahun_beli")]
    [InlineData("\"words\": [\"lokasi\"]", "\"words\": [\"per\"]", "catalog.fields.rak.words")]
    [InlineData("\"tahun_beli\": {", "\"teratas\": {", "catalog.fields.teratas")]
    public void A_word_can_only_mean_one_thing(string original, string replacement, string field) => AssertRefused(original, replacement, field);

    /// <summary>"{umur}" would be the column's text in one place and the worked-out number in another.</summary>
    [Fact]
    public void A_worked_out_field_cannot_have_the_name_of_a_column() =>
        AssertRefused("\"catatan\": \"text\", ", "\"catatan\": \"text\", \"umur\": \"text\", ", "catalog.fields.umur");

    // --- Refused: the tools and the texts ---

    [Theory]
    [InlineData("\"name\": \"jumlah_barang\"", "\"name\": \"Jumlah Barang\"", "tools.count.name")]
    [InlineData("\"name\": \"jumlah_barang\"", "\"name\": \"bantuan_barang\"", "tools.help.name")]
    [InlineData("\"description\": \"List the goods.\"", "\"description\": \"\"", "tools.list.description")]
    [InlineData("\"per\": \"What to count by: rak or umur.\", ", "", "tools.count.arguments.per")]
    [InlineData("\"urut\": \"What to sort by.\"", "\"per\": \"What to count by.\"", "tools.list.arguments.per")]
    [InlineData("\"hitung\": \"What to work out instead.\"", "\"hitung\": \" \"", "tools.count.arguments.hitung")]
    [InlineData("\"description\": \"List the goods.\"", "\"description\": \"List the goods.\", \"shown\": { \"title\": \" \" }", "tools.list.shown.title")]
    [InlineData("\"description\": \"List the goods.\"", "\"description\": \"List the goods.\", \"shown\": { \"title\": \"Barang\", \"counts\": \"\" }", "tools.list.shown.counts")]
    [InlineData("\"description\": \"Count the goods per group.\"", "\"description\": \"Count the goods per group.\", \"shown\": { \"title\": \"Barang\" }", "tools.count.shown")]
    [InlineData("prompts/gudang-help.md", "prompts/gudang-hlep.md", "tools.help.text")]
    [InlineData("prompts/gudang-help.md", "prompts/gudang-kosong.md", "tools.help.text")]
    [InlineData("prompts/gudang-instructions.md", "../secrets.md", "texts.instructions")]
    [InlineData("prompts/gudang-instructions.md", "customer.json", "texts.instructions")]
    [InlineData("\"tag\": \"goods_data\"", "\"tag\": \"goods data\"", "texts.answer.tag")]
    [InlineData("\"chartCounts\": \"goods or orders\"", "\"chartCounts\": \" \"", "texts.answer.chartCounts")]
    [InlineData("\"asked\": \"The warehouse system was asked for its goods to answer the user's question\",", "", "texts.answer.asked")]
    [InlineData("\"when\": \"list\"", "\"when\": \"daftar\"", "texts.answer.rules")]
    [InlineData("{ \"text\": \"Answer only from this data.\" }", "{ \"text\": \"\" }", "texts.answer.rules")]
    [InlineData("\"topic\": \"goods\", ", "", "texts.followUp.topic")]
    public void The_tools_and_the_texts_are_checked(string original, string replacement, string field) => AssertRefused(original, replacement, field);

    [Fact]
    public void An_unknown_placeholder_in_a_prompt_file_is_refused_with_the_ones_there_are()
    {
        var error = Assert.Throws<InvalidConfigurationException>(() => RestConnectorReader.Read(
            WarehouseFile.Name,
            WarehouseFile.Complete,
            path => path == "prompts/gudang-instructions.md" ? "Today is {tanggal}." : WarehouseFile.Text(path)));

        var problem = Assert.Single(error.Problems);
        Assert.Contains("'texts.instructions'", problem.Message, StringComparison.Ordinal);
        Assert.Contains("{tanggal}", problem.Message, StringComparison.Ordinal);
        Assert.Contains("{today}, {weekday}", problem.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void Any_value_can_be_missing_without_the_reader_failing() => EveryValueMissing.NeverFailsTheReader(WarehouseFile.Complete, json => WarehouseFile.Read(json), atLeast: 150);

    private static (int, string) Said(PickerLine line) => (line.Order, line.Text);

    private static ConfigurationProblem Named(IReadOnlyList<ConfigurationProblem> problems, string field) =>
        Assert.Single(problems, problem => problem.Message.StartsWith($"'{field}' ", StringComparison.Ordinal));

    private static int LineOf(string text) => WarehouseFile.Complete[..WarehouseFile.Complete.IndexOf(text, StringComparison.Ordinal)].Count(character => character == '\n') + 1;

    private static void AssertRefused(string original, string replacement, string field) => Named(Refused(WarehouseFile.With(original, replacement)), field);

    private static IReadOnlyList<ConfigurationProblem> Refused(string json) =>
        Assert.Throws<InvalidConfigurationException>(() => WarehouseFile.Read(json)).Problems;
}
