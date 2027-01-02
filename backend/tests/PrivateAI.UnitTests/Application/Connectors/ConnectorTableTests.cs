using System.Text.Json;
using PrivateAI.SharedKernel.Tables;
using PrivateAI.Sources.Connectors;
using static PrivateAI.SharedKernel.Tables.TableColumnKind;

namespace PrivateAI.UnitTests.Application.Connectors;

/// <summary>A table of what a system returned: its rows copied by code, with the words of the connector file.</summary>
public sealed class ConnectorTableTests
{
    private const string Deliveries = """
        {"rows":[
          {"no":"D-1","status":"waiting","day":"2026-12-02","at":"08:15","boxes":40,"late":true,"driver":{"name":"Budi"}},
          {"no":"D-2","status":"sent","day":"2026-12-03","at":"09:00","boxes":2.5,"late":false,"note":"  "},
          {"no":"D-3","status":"lost","day":null,"at":null,"boxes":null,"late":null}]}
        """;

    private static readonly ConnectorWordList Statuses = new("status", [new("waiting", ["menunggu"]), new("sent", ["terkirim"]), new("lost", ["status hilang"])]);
    private static readonly ConnectorWordList Groups = new("pengelompokan", [new("status", []), new("driver", ["sopir"]), new("month", ["bulan"])]);

    private static readonly ConnectorToolSettings Counting = new(Sha256: null, new ConnectorChartMapping("group", "count", "Kiriman") { By = "per", People = ["driver"] })
    {
        Words = new Dictionary<string, ConnectorWordList> { ["per"] = Groups, ["status"] = Statuses },
        Table = [new("Kelompok", "group"), new("Jumlah", "count")],
    };

    /// <summary>A system of which the file says nothing but the tool: what it gives is shown, except what does not fit in a cell.</summary>
    [Fact]
    public void Without_columns_in_the_file_every_column_is_shown_by_its_own_name()
    {
        var table = Table(new ConnectorToolSettings(Sha256: null, Chart: null), Deliveries)!;

        Assert.Equal([new("no", Text), new("status", Text), new("day", Date), new("at", Time), new("boxes", Number), new("late", Text), new("note", Text)], table.Columns);
        Assert.Equal(["D-1|waiting|2026-12-02|08:15|40|Ya|-", "D-2|sent|2026-12-03|09:00|2.5|Tidak|-", "D-3|lost|-|-|-|-|-"], Rows(table));
        Assert.False(table.MayBeSaved);
    }

    [Fact]
    public void The_file_says_which_columns_there_are_and_its_words_name_the_values()
    {
        var settings = new ConnectorToolSettings(Sha256: null, Chart: null)
        {
            Words = new Dictionary<string, ConnectorWordList> { ["status"] = Statuses },
            Table = [new("Status", "status"), new("Nomor", "no"), new("Truk", "truck")],
        };

        var table = Table(settings, Deliveries)!;

        Assert.Equal(["Status", "Nomor"], table.Columns.Select(column => column.Name)); // no row has a truck
        Assert.Equal(["menunggu|D-1", "terkirim|D-2", "hilang|D-3"], Rows(table)); // not "status hilang" under "Status"
    }

    [Theory]
    [InlineData("status", "Status", "menunggu|7", true)]
    [InlineData("month", "Bulan", "waiting|7", true)]
    [InlineData("driver", "Sopir", "waiting|7", false)] // a row per person is not saved
    public void Counts_say_what_they_are_per(string group, string title, string row, bool mayBeSaved)
    {
        var table = Table(Counting, """{"rows":[{"group":"waiting","count":7}]}""", group)!;

        Assert.Equal([title, "Jumlah"], table.Columns.Select(column => column.Name));
        Assert.Equal([row], Rows(table));
        Assert.Equal(mayBeSaved, table.MayBeSaved);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("""{"no":"D-1"}""")]
    [InlineData("""{"rows":[]}""")]
    [InlineData("""{"rows":["D-1"]}""")]
    [InlineData("""{"rows":{"no":"D-1"}}""")]
    [InlineData("""["D-1"]""")]
    public void What_is_not_a_list_of_rows_is_no_table(string? structured) => Assert.Null(Table(new ConnectorToolSettings(Sha256: null, Chart: null), structured));

    private static DataTable? Table(ConnectorToolSettings settings, string? structured, string? group = null) =>
        ConnectorTable.Of(settings, structured is null ? null : JsonDocument.Parse(structured).RootElement, group);

    private static IEnumerable<string> Rows(DataTable table) => table.Rows.Select(row => string.Join('|', row.Select(cell => cell ?? "-")));
}
