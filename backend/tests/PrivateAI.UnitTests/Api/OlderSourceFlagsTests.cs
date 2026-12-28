using PrivateAI.API.Chat;

namespace PrivateAI.UnitTests.Api;

/// <summary>The older flag useKnowledge becomes a source before anything else sees the request.</summary>
public sealed class OlderSourceFlagsTests
{
    [Theory]
    [InlineData(null, false, null)]
    [InlineData("auto", false, "auto")]
    [InlineData("gudang", false, "gudang")]
    [InlineData(null, true, "documents")]
    [InlineData("documents", true, "documents")]
    public void The_flag_names_the_documents(string? source, bool knowledge, string? expected)
    {
        var named = OlderSourceFlags.SourceOf(new SendMessageRequest(null, "halo", null, knowledge, source));

        Assert.Null(named.Invalid);
        Assert.Equal(expected, named.Value);
    }

    [Theory]
    [InlineData("gudang")]
    [InlineData("auto")]
    public void The_flag_next_to_another_source_is_refused(string source) =>
        Assert.Equal("source", OlderSourceFlags.SourceOf(new SendMessageRequest(null, "halo", null, UseKnowledge: true, Source: source)).Invalid?.Field);
}
