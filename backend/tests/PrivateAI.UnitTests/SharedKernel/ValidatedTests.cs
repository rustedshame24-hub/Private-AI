using PrivateAI.SharedKernel.Messaging;

namespace PrivateAI.UnitTests.SharedKernel;

public sealed class ValidatedTests
{
    [Fact]
    public void Accepted_input_has_a_value()
    {
        var result = Validated.Accept(5);

        Assert.Null(result.Invalid);
        Assert.Equal(5, result.Value);
    }

    /// <summary>A caller that forgets to check must not carry on with an empty value.</summary>
    [Fact]
    public void Refused_input_has_no_value_to_read()
    {
        var result = Validated.Reject<int>(new InvalidInput("limit", "Too many."));

        Assert.Equal("limit", result.Invalid?.Field);
        Assert.Throws<InvalidOperationException>(() => result.Value);
    }

    [Theory]
    [InlineData(null, true)]
    [InlineData(1, true)]
    [InlineData(200, true)]
    [InlineData(0, false)]
    [InlineData(201, false)]
    public void A_list_returns_1_to_200_rows(int? limit, bool accepted)
    {
        var invalid = ListLimit.Validate(limit);

        Assert.Equal(accepted ? null : new InvalidInput("limit", "limit must be between 1 and 200."), invalid);
    }
}
