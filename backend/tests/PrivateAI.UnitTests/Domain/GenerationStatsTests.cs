using PrivateAI.Domain.Conversations;

namespace PrivateAI.UnitTests.Domain;

public sealed class GenerationStatsTests
{
    [Fact]
    public void TokensPerSecond_is_completion_tokens_divided_by_generation_seconds()
    {
        var stats = new GenerationStats(promptTokens: 30, completionTokens: 100, duration: TimeSpan.FromSeconds(4));

        Assert.Equal(25, stats.TokensPerSecond, precision: 3);
    }

    [Fact]
    public void TokensPerSecond_is_zero_when_duration_is_unknown()
    {
        var stats = new GenerationStats(promptTokens: 30, completionTokens: 50, duration: TimeSpan.Zero);

        Assert.Equal(0, stats.TokensPerSecond);
    }

    [Theory]
    [InlineData(-1, 0, 0)]
    [InlineData(0, -1, 0)]
    [InlineData(0, 0, -1)]
    public void Negative_values_are_rejected(int promptTokens, int completionTokens, int durationMilliseconds)
    {
        Assert.Throws<ArgumentOutOfRangeException>(
            () => new GenerationStats(promptTokens, completionTokens, TimeSpan.FromMilliseconds(durationMilliseconds)));
    }
}
