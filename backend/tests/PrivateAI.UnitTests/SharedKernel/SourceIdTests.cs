using PrivateAI.SharedKernel.Chat;

namespace PrivateAI.UnitTests.SharedKernel;

/// <summary>The id of an answer source: the same rule for the built-in ones and for a connector file's id.</summary>
public sealed class SourceIdTests
{
    [Theory]
    [InlineData("hr")]
    [InlineData("attendance")]
    [InlineData("maintenance-b2")]
    [InlineData("a2345678901234567890123456789012")]
    public void An_id_is_2_to_32_lowercase_letters_digits_and_hyphens(string value)
    {
        Assert.True(SourceId.IsValid(value));
        Assert.Equal(value, new SourceId(value).Value);
        Assert.Equal(value, new SourceId(value).ToString());
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData(" ")]
    [InlineData("a")]
    [InlineData("Attendance")]
    [InlineData("2gudang")]
    [InlineData("gudang utama")]
    [InlineData("gudang\n")]
    [InlineData("a23456789012345678901234567890123")]
    public void Anything_else_is_refused(string? value)
    {
        Assert.False(SourceId.IsValid(value));
        Assert.ThrowsAny<ArgumentException>(() => new SourceId(value!));
    }

    [Fact]
    public void Two_ids_with_the_same_text_are_equal() => Assert.Equal(new SourceId("gudang"), new SourceId("gudang"));
}
