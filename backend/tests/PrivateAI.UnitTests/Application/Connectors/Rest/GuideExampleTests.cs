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

    // A file as the guide shows it: its path on a line of its own, then the block with its content.
    [GeneratedRegex(@"^`(?<path>(?:connectors|prompts)/gudang[a-z-]*\.(?:json|md))`:\n\n```\w+\n(?<content>.*?)\n```$", RegexOptions.Multiline | RegexOptions.Singleline)]
    private static partial Regex Example();
}
