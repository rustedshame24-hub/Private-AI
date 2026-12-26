using PrivateAI.Chat.Application;

namespace PrivateAI.UnitTests.Application;

public sealed class ChatReplyChoiceTests
{
    [Theory]
    [InlineData("")]
    [InlineData("  ")]
    public void Requires_a_field_name(string field)
    {
        Assert.Throws<ArgumentException>(() => new ChatReplyChoice(field, ["absensi"]));
    }

    [Fact]
    public void Requires_at_least_one_value()
    {
        Assert.Throws<ArgumentException>(() => new ChatReplyChoice("sumber", []));
    }

    [Fact]
    public void Every_value_must_have_text()
    {
        Assert.Throws<ArgumentException>(() => new ChatReplyChoice("sumber", ["absensi", " "]));
    }
}
