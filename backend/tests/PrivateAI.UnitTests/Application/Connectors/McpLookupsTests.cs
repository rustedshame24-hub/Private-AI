using PrivateAI.SharedKernel.Tools;
using PrivateAI.Sources.Connectors;

namespace PrivateAI.UnitTests.Application.Connectors;

/// <summary>
/// What was looked up in a system that brings its own tools, in a sentence for the user. The tools are the vendor's, so what the
/// connector file says about them is all there is: a title, and the words users have for the values.
/// </summary>
public sealed class McpLookupsTests
{
    private const string File = """
        {
          "id": "gudang", "type": "mcp", "url": "http://localhost:5096/mcp",
          "source": { "label": "Gudang", "description": "Stock of goods in the warehouse." },
          "words": {
            "item": { "label": "barang", "values": { "BX-1": ["kardus"], "BX-2": ["lakban"] } },
            "state": { "label": "status kiriman", "values": { "sent": ["dikirim"], "on_hold": ["tertahan"], "lost": [] } },
            "late": { "label": "kiriman yang terlambat", "values": { "true": ["terlambat"] } },
            "rank": { "label": "prioritas", "values": { "high": ["prioritas tinggi"] } },
            "group": { "label": "pengelompokan", "values": { "rack": ["rak"], "month": ["bulan"] } }
          },
          "tools": {
            "stock_summary": {
              "shown": { "title": "Stok", "counts": "kelompok" },
              "chart": { "label": "group", "value": "count", "title": "Stok", "by": "group_by" },
              "words": { "group_by": "group", "item": "item" },
              "period": { "from": "from", "to": "to", "month": "last" }
            },
            "list_deliveries": {
              "shown": { "title": "Kiriman" },
              "words": { "item": "item", "status": "state", "overdue": "late", "priority": "rank" }
            },
            "get_delivery": {}
          }
        }
        """;

    private static readonly ILookupView Lookups = ConnectorLookups.Of(McpConnectorReader.Read("gudang.json", File));

    [Fact]
    public void A_summary_says_what_it_is_per_and_of_which_days() =>
        Assert.Equal(
            new LookupText("Stok per rak, barang BX-1, 1–31 Des 2026: 8 kelompok", new DateOnly(2026, 12, 1), new DateOnly(2026, 12, 31)),
            Lookups.Describe(Call("stock_summary", 8, ("group_by", "rack"), ("item", "BX-1"), ("from", "2026-12-01"), ("to", "2026-12-31"), ("chart", "bar"))));

    [Theory]
    [InlineData("status", "on_hold", "Kiriman, status kiriman tertahan: 3 baris")]
    [InlineData("status", "lost", "Kiriman, status kiriman lost: 3 baris")]
    [InlineData("status", "returned", "Kiriman, status kiriman returned: 3 baris")]
    [InlineData("overdue", "true", "Kiriman, kiriman yang terlambat: 3 baris")]
    [InlineData("priority", "high", "Kiriman, prioritas tinggi: 3 baris")]
    public void A_value_is_what_the_users_call_it(string argument, string value, string sentence) =>
        Assert.Equal(sentence, Lookups.Describe(Call("list_deliveries", 3, (argument, value)))!.Text);

    [Fact]
    public void Without_arguments_there_is_only_what_was_looked_up() => Assert.Equal("Kiriman: 3 baris", Lookups.Describe(Call("list_deliveries", 3))!.Text);

    [Fact]
    public void A_tool_without_a_title_is_shown_by_its_name_and_so_is_one_that_is_gone()
    {
        Assert.Equal("get_delivery (number DO-12): 1 baris", Lookups.Describe(Call("get_delivery", 1, ("number", "DO-12")))!.Text);
        Assert.Equal("old_summary (group_by rack): 8 baris", Lookups.Describe(Call("old_summary", 8, ("group_by", "rack")))!.Text);
    }

    [Theory]
    [InlineData("sent", 1)]
    [InlineData("on_hold", 2)]
    [InlineData("lost", 3)]
    [InlineData("returned", null)]
    public void A_value_has_the_place_the_file_gives_it(string value, int? place) => Assert.Equal(place, Lookups.PlaceOf(value));

    private static Lookup Call(string tool, int records, params (string Name, string Value)[] arguments) =>
        new(tool, arguments.ToDictionary(argument => argument.Name, argument => argument.Value), Succeeded: true, records, new DateOnly(2026, 12, 20));
}
