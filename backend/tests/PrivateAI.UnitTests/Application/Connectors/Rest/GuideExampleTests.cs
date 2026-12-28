using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using PrivateAI.Sources.Connectors.Rest;
using PrivateAI.UnitTests.Architecture;

namespace PrivateAI.UnitTests.Application.Connectors.Rest;

/// <summary>Whoever connects a system starts from the example in the guide, so it has to be a file that can be used.</summary>
public sealed partial class GuideExampleTests
{
    [Fact]
    public void The_example_of_the_guide_can_be_used_as_it_is()
    {
        var files = Example().Matches(File.ReadAllText(Repository.ConnectorGuide).ReplaceLineEndings("\n"))
            .ToDictionary(file => file.Groups["path"].Value, file => file.Groups["content"].Value);

        var gudang = RestConnectorReader.Read("gudang.json", files["connectors/gudang.json"], files.GetValueOrDefault);

        Assert.Equal(["daftar_barang", "jumlah_barang", "bantuan_barang"], RestToolbox.ToolsOf(gudang).Select(tool => tool.Name));
        Assert.Equal(3, files.Count);
    }

    /// <summary>The excerpt for data per period shows the keys of <see cref="OrdersFile"/>, which many tests read.</summary>
    [Fact]
    public void The_excerpt_for_data_per_period_is_from_a_file_that_can_be_used()
    {
        var excerpt = Json($"{{{PeriodExcerpt().Match(File.ReadAllText(Repository.ConnectorGuide).ReplaceLineEndings("\n")).Groups["content"].Value}}}");
        var orders = Json(OrdersFile.Complete);

        foreach (var list in (string[])["orders", "monthly", "goods"])
        {
            var (shown, used) = (excerpt["data"]![list]!, orders["data"]![list]!);
            Assert.Equal((string?)used["path"], (string?)shown["path"]);
            Assert.True(JsonNode.DeepEquals(used["period"], shown["period"]), $"data.{list}.period");
            Assert.All(shown["columns"]!.AsObject(), column => Assert.True(JsonNode.DeepEquals(used["columns"]![column.Key], column.Value), column.Key));
        }

        Assert.All(excerpt["catalog"]!.AsObject(), key => Assert.True(JsonNode.DeepEquals(orders["catalog"]![key.Key], key.Value), $"catalog.{key.Key}"));
    }

    private static JsonNode Json(string text) =>
        JsonNode.Parse(text, documentOptions: new JsonDocumentOptions { CommentHandling = JsonCommentHandling.Skip, AllowTrailingCommas = true })!;

    // A file as the guide shows it: its path on a line of its own, then the block with its content.
    [GeneratedRegex(@"^`(?<path>(?:connectors|prompts)/gudang[a-z-]*\.(?:json|md))`:\n\n```\w+\n(?<content>.*?)\n```$", RegexOptions.Multiline | RegexOptions.Singleline)]
    private static partial Regex Example();

    [GeneratedRegex(@"^### Data per periode\n.*?```jsonc\n(?<content>.*?)\n```$", RegexOptions.Multiline | RegexOptions.Singleline)]
    private static partial Regex PeriodExcerpt();
}
