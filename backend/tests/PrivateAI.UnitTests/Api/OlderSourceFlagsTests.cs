using PrivateAI.API.Chat;

namespace PrivateAI.UnitTests.Api;

/// <summary>The older flags (useKnowledge and the like) become a source before anything else sees the request.</summary>
public sealed class OlderSourceFlagsTests
{
    [Theory]
    [InlineData(null, false, false, null)]
    [InlineData("auto", false, false, "auto")]
    [InlineData("gudang", false, false, "gudang")]
    [InlineData(null, true, false, "documents")]
    [InlineData(null, false, true, "attendance")]
    [InlineData("documents", true, false, "documents")]
    public void A_flag_names_its_source(string? source, bool knowledge, bool attendance, string? expected)
    {
        var named = OlderSourceFlags.SourceOf(new SendMessageRequest(null, "halo", null, knowledge, attendance, source));

        Assert.Null(named.Invalid);
        Assert.Equal(expected, named.Value);
    }

    [Theory]
    [InlineData("attendance")]
    [InlineData("auto")]
    public void A_flag_naming_another_source_than_source_is_refused(string source) =>
        Assert.Equal("source", OlderSourceFlags.SourceOf(new SendMessageRequest(null, "halo", null, UseKnowledge: true, Source: source)).Invalid?.Field);

    [Fact]
    public void Two_flags_are_refused()
    {
        var refused = OlderSourceFlags.SourceOf(new SendMessageRequest(null, "halo", null, UseKnowledge: true, UseAttendance: true)).Invalid;

        Assert.Equal("useAttendance", refused?.Field);
        Assert.StartsWith("Choose one answer source", refused?.Error, StringComparison.Ordinal);
    }
}
