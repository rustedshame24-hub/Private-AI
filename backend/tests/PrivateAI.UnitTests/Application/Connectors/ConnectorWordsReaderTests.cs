using PrivateAI.SharedKernel.Configuration;
using PrivateAI.Sources.Connectors;

namespace PrivateAI.UnitTests.Application.Connectors;

/// <summary>What a company calls the vendor's values, and which arguments are dates, as its connector file says (ADR-0027).</summary>
public sealed class ConnectorWordsReaderTests
{
    private const string FileName = "gudang.json";

    private const string Complete = """
        {
          "id": "gudang", "type": "mcp", "url": "http://localhost:5096/mcp",
          "source": { "label": "Gudang", "description": "Stock." },
          "words": {
            "orderStatus": {
              "label": "status pesanan",
              "values": { "open": ["terbuka", "belum dikirim"], "sent": ["terkirim"] }
            },
            "shelf": { "label": "rak", "values": { "R-01": ["Rak Depan"], "R-02": [] } }
          },
          "tools": {
            "daftar_pesanan": {
              "words": { "status": "orderStatus", "rak": "shelf" },
              "period": { "from": "dari", "to": "sampai", "month": "next" }
            },
            "cek_stok": { "period": { "from": "dari", "to": "sampai" } },
            "cek_rak": {}
          }
        }
        """;

    [Fact]
    public void Each_argument_gets_the_words_of_its_list()
    {
        var words = Read(Complete).Tools["daftar_pesanan"].Words;

        Assert.Equal(["rak", "status"], words.Keys.Order(StringComparer.Ordinal));
        Assert.Equal("status pesanan", words["status"].Label);
        Assert.Equal(["open", "sent"], words["status"].Values.Select(known => known.Value));
        Assert.Equal(["terbuka", "belum dikirim"], words["status"].Values[0].Words);
    }

    [Fact]
    public void A_value_without_other_words_is_known_by_its_own_name() =>
        Assert.Empty(Read(Complete).Tools["daftar_pesanan"].Words["rak"].Values.Single(known => known.Value == "R-02").Words);

    [Fact]
    public void The_period_names_the_two_dates_and_which_month_is_meant_without_a_year()
    {
        var tools = Read(Complete).Tools;

        Assert.Equal(new ConnectorPeriod("dari", "sampai", MonthWithoutYear.Next), tools["daftar_pesanan"].Period);
        Assert.Equal(new ConnectorPeriod("dari", "sampai", MonthWithoutYear.Last), tools["cek_stok"].Period);
    }

    [Fact]
    public void A_tool_without_words_and_period_stays_as_it_is()
    {
        var tool = Read(Complete).Tools["cek_rak"];

        Assert.Empty(tool.Words);
        Assert.Null(tool.Period);
    }

    [Theory]
    [InlineData("\"label\": \"status pesanan\",", "", "words.orderStatus.label")]
    [InlineData("\"values\": { \"R-01\": [\"Rak Depan\"], \"R-02\": [] }", "\"values\": {}", "words.shelf.values")]
    [InlineData("\"terkirim\"", "\" \"", "words.orderStatus.values.sent")]
    [InlineData("\"terkirim\"", "\"--\"", "words.orderStatus.values.sent")]
    [InlineData("\"R-02\"", "\" \"", "words.shelf.values")]
    [InlineData("\"status\": \"orderStatus\"", "\"status\": \"orderstatus\"", "tools.daftar_pesanan.words.status")]
    [InlineData("\"from\": \"dari\", \"to\": \"sampai\", \"month\": \"next\"", "\"from\": \"dari\"", "tools.daftar_pesanan.period.to")]
    [InlineData("\"from\": \"dari\", \"to\": \"sampai\", \"month\": \"next\"", "\"from\": \"dari\", \"to\": \"dari\"", "tools.daftar_pesanan.period.to")]
    [InlineData("\"month\": \"next\"", "\"month\": \"before\"", "tools.daftar_pesanan.period.month")]
    [InlineData("\"rak\": \"shelf\"", "\"dari\": \"shelf\"", "tools.daftar_pesanan.words.dari")]
    public void A_mistake_is_refused_with_its_field(string original, string replacement, string field)
    {
        var problem = Assert.Single(Refused(Complete.Replace(original, replacement, StringComparison.Ordinal)).Problems);

        Assert.StartsWith($"'{field}' ", problem.Message, StringComparison.Ordinal);
        Assert.NotNull(problem.Line);
    }

    /// <summary>Nobody could tell which one the user means, so the filter would be a guess.</summary>
    [Theory]
    [InlineData("terbuka")]
    [InlineData("Belum-Dikirim")]
    [InlineData("OPEN")]
    public void One_word_for_two_values_of_a_list_is_refused_with_both(string word)
    {
        var problem = Assert.Single(Refused(Complete.Replace("\"terkirim\"", $"\"{word}\"", StringComparison.Ordinal)).Problems);

        Assert.Contains($"'{word}'", problem.Message, StringComparison.Ordinal);
        Assert.Contains("'open'", problem.Message, StringComparison.Ordinal);
        Assert.Contains("'sent'", problem.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void Two_lists_may_use_the_same_word() =>
        Assert.Equal(["terbuka"], Read(Complete.Replace("\"Rak Depan\"", "\"terbuka\"", StringComparison.Ordinal)).Tools["daftar_pesanan"].Words["rak"].Values[0].Words);

    [Fact]
    public void The_same_word_twice_for_one_value_is_no_mistake() =>
        Assert.NotEmpty(Read(Complete.Replace("\"terkirim\"", "\"terkirim\", \"Terkirim\", \"sent\"", StringComparison.Ordinal)).Tools);

    [Fact]
    public void What_the_system_does_not_have_is_read_as_the_file_names_it()
    {
        Assert.Equal(["harga", "Biaya Kirim"], Read(WithNotAvailable("\"harga\", \" Biaya Kirim \"")).NotAvailable);
        Assert.Empty(Read(Complete).NotAvailable);
    }

    [Theory]
    [InlineData("\"harga\", \" \"")]
    [InlineData("\"--\"")]
    public void An_empty_word_for_what_the_system_does_not_have_is_refused(string words)
    {
        var problem = Assert.Single(Refused(WithNotAvailable(words)).Problems);

        Assert.StartsWith("'notAvailable' has an empty word", problem.Message, StringComparison.Ordinal);
    }

    /// <summary>Every question about that value would be answered with "the system does not have this".</summary>
    [Theory]
    [InlineData("terbuka", "words.orderStatus", "open")]
    [InlineData("Belum-Dikirim", "words.orderStatus", "open")]
    [InlineData("SENT", "words.orderStatus", "sent")]
    [InlineData("r-02", "words.shelf", "R-02")]
    public void A_word_a_list_takes_for_a_value_cannot_also_be_what_the_system_does_not_have(string word, string list, string value)
    {
        var problem = Assert.Single(Refused(WithNotAvailable($"\"{word}\"")).Problems);

        Assert.StartsWith("'notAvailable' ", problem.Message, StringComparison.Ordinal);
        Assert.Contains($"'{word}'", problem.Message, StringComparison.Ordinal);
        Assert.Contains($"'{list}'", problem.Message, StringComparison.Ordinal);
        Assert.Contains($"'{value}'", problem.Message, StringComparison.Ordinal);
    }

    private static string WithNotAvailable(string words) =>
        Complete.Replace("\"description\": \"Stock.\" },", $"\"description\": \"Stock.\" }},\n  \"notAvailable\": [{words}],", StringComparison.Ordinal);

    private static ConnectorDefinition Read(string json) => ConnectorDefinitionReader.Read(FileName, json);

    private static InvalidConfigurationException Refused(string json) =>
        Assert.Throws<InvalidConfigurationException>(() => Read(json));
}
