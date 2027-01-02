using PrivateAI.SharedKernel.Configuration;
using PrivateAI.Sources.Connectors;

namespace PrivateAI.UnitTests.Application.Connectors;

/// <summary>A connector file is read strictly: a mistake stops the start with a message that says where.</summary>
public sealed class McpConnectorReaderTests
{
    private const string FileName = "gudang.json";
    private const string PinnedHash = "0123456789abcdef0123456789abcdef0123456789abcdef0123456789abcdef";

    private const string Complete = $$"""
        {
          // Comments are allowed: a connector file is written by hand.
          "id": "gudang",
          "type": "mcp",
          "url": "http://localhost:5096/mcp",
          "timeoutSeconds": 15,
          "retries": 2,
          "failuresBeforePause": 5,
          "pauseSeconds": 60,
          "maxResultCharacters": 8000,
          "source": {
            "label": "Gudang",
            "about": "Stok barang di gudang.",
            "description": "Stock of goods in the warehouse.",
            "examples": ["stok kardus tinggal berapa?", "barang masuk minggu ini"],
            "dataWords": ["stok", " barang masuk "],
            "everything": " semua barang "
          },
          "instructions": "Items are named in Indonesian.",
          "tools": {
            "cek_stok": { "sha256": "{{PinnedHash}}" },
            "ringkasan_stok": { "sha256": "{{PinnedHash}}", "chart": { "label": "group", "value": "count", "title": "Stok" } },
            "barang_masuk": {}
          },
          "testQuestions": [
            { "question": "sisa kardus?", "tool": "cek_stok", "arguments": { "barang": "kardus" } },
            { "question": "barang masuk apa saja?", "tool": "barang_masuk" }
          ],
        }
        """;

    [Fact]
    public void A_complete_file_is_read()
    {
        var definition = McpConnectorReader.Read(FileName, Complete);

        Assert.Equal("gudang", definition.Id);
        Assert.Equal("mcp", definition.Type);
        Assert.Equal(new Uri("http://localhost:5096/mcp"), definition.Url);
        Assert.Equal(TimeSpan.FromSeconds(15), definition.Timeout);
        Assert.Equal(new ConnectorFailurePolicy(2, 5, TimeSpan.FromSeconds(60)), definition.FailurePolicy);
        Assert.Equal(8000, definition.MaxResultCharacters);
        Assert.Equal("Gudang", definition.Source.Label);
        Assert.Equal("gudang", definition.Source.Id);
        Assert.Equal("Stock of goods in the warehouse.", definition.Source.Description);
        Assert.Equal("Stok barang di gudang.", definition.Source.About);
        Assert.Equal(["stok kardus tinggal berapa?", "barang masuk minggu ini"], definition.Source.Examples);
        Assert.Equal(["stok", "barang masuk"], definition.Source.Words.Data);
        Assert.Equal(("semua barang", false), (definition.Source.Words.Everything, definition.Source.Words.NeedsPeriod));
        Assert.Equal("Items are named in Indonesian.", definition.Instructions);
    }

    [Fact]
    public void The_tools_are_read_with_their_fingerprint_and_chart()
    {
        var tools = McpConnectorReader.Read(FileName, Complete).Tools;

        Assert.Equal(["barang_masuk", "cek_stok", "ringkasan_stok"], tools.Keys.Order(StringComparer.Ordinal));
        Assert.Equal(new ConnectorToolSettings(PinnedHash, Chart: null), tools["cek_stok"]);
        Assert.Equal(new ConnectorChartMapping("group", "count", "Stok"), tools["ringkasan_stok"].Chart);
        Assert.Equal(new ConnectorToolSettings(Sha256: null, Chart: null), tools["barang_masuk"]);
    }

    [Fact]
    public void Timeout_failure_policy_result_size_instructions_and_examples_have_defaults()
    {
        var definition = McpConnectorReader.Read(FileName, """
            {
              "id": "gudang", "type": "mcp", "url": "https://gudang.example/mcp",
              "source": { "label": "Gudang", "description": "Stock." },
              "tools": { "cek_stok": {} }
            }
            """);

        Assert.Equal(TimeSpan.FromSeconds(10), definition.Timeout);
        Assert.Equal(new ConnectorFailurePolicy(1, 3, TimeSpan.FromSeconds(30)), definition.FailurePolicy);
        Assert.Equal(6000, definition.MaxResultCharacters);
        Assert.Equal(string.Empty, definition.Instructions);
        Assert.Empty(definition.Source.Examples);
        Assert.Null(definition.Source.About);
        Assert.Empty(definition.TestQuestions);
    }

    [Fact]
    public void The_test_questions_are_read_with_the_call_they_expect()
    {
        var questions = McpConnectorReader.Read(FileName, Complete).TestQuestions;

        Assert.Equal([("sisa kardus?", "cek_stok"), ("barang masuk apa saja?", "barang_masuk")], questions.Select(question => (question.Question, question.Tool)));
        Assert.Equal(new Dictionary<string, string> { ["barang"] = "kardus" }, questions[0].Arguments);
        Assert.Empty(questions[1].Arguments);
    }

    /// <summary>Such a question could never pass, whatever the model does.</summary>
    [Theory]
    [InlineData("\"question\": \"sisa kardus?\", ", "", "has a question without text")]
    [InlineData("\"tool\": \"cek_stok\"", "\"tool\": \"cek_stock\"", "'cek_stock' for \"sisa kardus?\"")]
    [InlineData("\"tool\": \"cek_stok\", ", "", "\"sisa kardus?\"")]
    [InlineData("\"barang\": \"kardus\"", "\"barang\": \" \"", "'barang' of \"sisa kardus?\"")]
    public void A_test_question_that_can_never_pass_is_refused(string original, string replacement, string named)
    {
        var problem = Assert.Single(Refused(Complete.Replace(original, replacement, StringComparison.Ordinal)).Problems);

        Assert.Contains("testQuestions", problem.Message, StringComparison.Ordinal);
        Assert.Contains(named, problem.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void An_empty_text_for_the_start_page_is_refused_and_not_shown_as_an_empty_entry() =>
        Assert.Contains("source.about", Refused(Complete.Replace("Stok barang di gudang.", " ", StringComparison.Ordinal)).Message, StringComparison.Ordinal);

    [Fact]
    public void A_misspelt_field_is_refused_with_the_file_and_the_field()
    {
        var error = Refused(Complete.Replace("\"instructions\"", "\"instructon\"", StringComparison.Ordinal));

        Assert.Contains(FileName, error.Message, StringComparison.Ordinal);
        Assert.Contains("instructon", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void A_file_that_is_not_json_is_refused_with_the_file()
    {
        Assert.Contains(FileName, Refused("{ \"id\": ").Message, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("Gudang")]
    [InlineData("g")]
    [InlineData("gudang besar")]
    [InlineData("1gudang")]
    [InlineData("gudang-yang-namanya-panjang-sekali")]
    [InlineData("auto")]
    public void An_id_must_be_a_short_lowercase_name(string id)
    {
        Assert.Contains("id", Refused(Complete.Replace("\"gudang\"", $"\"{id}\"", StringComparison.Ordinal)).Message, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("\"url\": \"http://localhost:5096/mcp\",", "url")]
    [InlineData("\"label\": \"Gudang\",", "source.label")]
    [InlineData("\"description\": \"Stock of goods in the warehouse.\",", "source.description")]
    public void Required_values_must_be_there(string removed, string field)
    {
        var error = Refused(Complete.Replace(removed, string.Empty, StringComparison.Ordinal));

        Assert.Contains(field, error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void A_word_for_the_data_must_not_be_empty() =>
        Assert.Contains("source.dataWords", Refused(Complete.Replace("\"stok\", \" barang", "\"\", \" barang", StringComparison.Ordinal)).Message, StringComparison.Ordinal);

    [Fact]
    public void How_everything_is_called_must_not_be_empty() =>
        Assert.Contains("source.everything", Refused(Complete.Replace(" semua barang ", " ", StringComparison.Ordinal)).Message, StringComparison.Ordinal);

    [Fact]
    public void A_connector_without_tools_is_refused()
    {
        var error = Refused("""
            { "id": "gudang", "type": "mcp", "url": "http://localhost:5096/mcp",
              "source": { "label": "Gudang", "description": "Stock." }, "tools": {} }
            """);

        Assert.Contains("tools", error.Message, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("ftp://localhost/mcp")]
    [InlineData("file:///C:/mcp")]
    [InlineData("localhost:5096/mcp")]
    public void Only_http_addresses_are_accepted(string url)
    {
        Assert.Contains("url", Refused(Complete.Replace("http://localhost:5096/mcp", url, StringComparison.Ordinal)).Message, StringComparison.Ordinal);
    }

    [Fact]
    public void Only_the_mcp_type_is_known()
    {
        var error = Refused(Complete.Replace("\"mcp\"", "\"rest\"", StringComparison.Ordinal));

        Assert.Contains("'mcp'", error.Message, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("\"timeoutSeconds\": 15", "\"timeoutSeconds\": 0", "timeoutSeconds")]
    [InlineData("\"timeoutSeconds\": 15", "\"timeoutSeconds\": 600", "timeoutSeconds")]
    [InlineData("\"retries\": 2", "\"retries\": 4", "retries")]
    [InlineData("\"retries\": 2", "\"retries\": -1", "retries")]
    [InlineData("\"failuresBeforePause\": 5", "\"failuresBeforePause\": 0", "failuresBeforePause")]
    [InlineData("\"pauseSeconds\": 60", "\"pauseSeconds\": 0", "pauseSeconds")]
    [InlineData("\"maxResultCharacters\": 8000", "\"maxResultCharacters\": 10", "maxResultCharacters")]
    public void Limits_must_be_sensible(string original, string replacement, string field)
    {
        Assert.Contains(field, Refused(Complete.Replace(original, replacement, StringComparison.Ordinal)).Message, StringComparison.Ordinal);
    }

    [Fact]
    public void A_fingerprint_is_64_lowercase_hexadecimal_characters()
    {
        var error = Refused(Complete.Replace($"\"cek_stok\": {{ \"sha256\": \"{PinnedHash}\" }}", "\"cek_stok\": { \"sha256\": \"ABC\" }", StringComparison.Ordinal));

        Assert.Contains("cek_stok", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void A_chart_needs_its_label_and_value_columns()
    {
        var error = Refused(Complete.Replace("\"value\": \"count\", ", string.Empty, StringComparison.Ordinal));

        Assert.Contains("ringkasan_stok", error.Message, StringComparison.Ordinal);
        Assert.Contains("chart.value", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void A_tool_says_what_its_lookup_is_called_and_what_its_chart_counts_in()
    {
        var tool = McpConnectorReader.Read(FileName, WithShownStock).Tools["ringkasan_stok"];

        Assert.Equal(new ConnectorLookupTitle("Stok", "Stok semua barang", "barang"), tool.Shown);
        Assert.Equal(("pcs", "per"), (tool.Chart!.Unit, tool.Chart.By));
        Assert.Equal(["month"], tool.Chart.Time);
        Assert.Equal(["picker"], tool.Chart.People);
        Assert.Equal([new("Kelompok", "group"), new("Jumlah", "count")], tool.Table);
    }

    [Theory]
    [InlineData("\"title\": \" Stok \", \"all\"", "\"all\"", "ringkasan_stok.shown.title")]
    [InlineData("\"counts\": \"barang\"", "\"counts\": \" \"", "ringkasan_stok.shown.counts")]
    [InlineData("\"all\": \"Stok semua barang\"", "\"all\": \"\"", "ringkasan_stok.shown.all")]
    [InlineData("\"unit\": \" pcs \"", "\"unit\": \"\"", "ringkasan_stok.chart.unit")]
    [InlineData("\"by\": \"per\"", "\"by\": \"rak\"", "ringkasan_stok.chart.by")]
    [InlineData("\"by\": \"per\", \"time\": [\"month\"], \"people\": [\"picker\"]", "\"time\": [\"month\"]", "ringkasan_stok.chart.time")] // time of what?
    [InlineData("\"time\": [\"month\"]", "\"time\": [\"week\"]", "ringkasan_stok.chart.time")]
    [InlineData("\"time\": [\"month\"]", "\"time\": [null]", "ringkasan_stok.chart.time")]
    [InlineData("\"people\": [\"picker\"]", "\"people\": [\"driver\"]", "ringkasan_stok.chart.people")]
    [InlineData("\"Jumlah\": \"count\"", "\"Jumlah\": \"\"", "ringkasan_stok.table")]
    [InlineData("{ \" Kelompok \": \"group\", \"Jumlah\": \"count\" }", "{}", "ringkasan_stok.table")]
    public void What_the_user_is_shown_is_checked(string original, string replacement, string field)
    {
        Assert.Contains(original, WithShownStock, StringComparison.Ordinal);

        Assert.Contains(field, Refused(WithShownStock.Replace(original, replacement, StringComparison.Ordinal)).Message, StringComparison.Ordinal);
    }

    private static string WithShownStock => Complete
        .Replace("\"chart\": { \"label\": \"group\", \"value\": \"count\", \"title\": \"Stok\" }", """
            "shown": { "title": " Stok ", "all": "Stok semua barang", "counts": "barang" },
            "chart": { "label": "group", "value": "count", "title": "Stok", "unit": " pcs ", "by": "per", "time": ["month"], "people": ["picker"] },
            "table": { " Kelompok ": "group", "Jumlah": "count" },
            "words": { "per": "group" }
            """, StringComparison.Ordinal)
        .Replace("\"tools\": {", """
            "words": { "group": { "label": "pengelompokan", "values": { "rack": ["rak"], "month": ["bulan"], "picker": ["petugas"] } } },
            "tools": {
            """, StringComparison.Ordinal);

    [Fact]
    public void Every_problem_is_named_at_once()
    {
        var error = Refused(Complete
            .Replace("\"mcp\"", "\"rest\"", StringComparison.Ordinal)
            .Replace("\"label\": \"Gudang\",", string.Empty, StringComparison.Ordinal));

        Assert.Contains("'mcp'", error.Message, StringComparison.Ordinal);
        Assert.Contains("source.label", error.Message, StringComparison.Ordinal);
    }

    private static InvalidConfigurationException Refused(string json) =>
        Assert.Throws<InvalidConfigurationException>(() => McpConnectorReader.Read(FileName, json));
}
