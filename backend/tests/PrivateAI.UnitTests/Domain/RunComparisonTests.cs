using PrivateAI.Learning.Domain;

namespace PrivateAI.UnitTests.Domain;

/// <summary>What changed between two runs (design R4, section 9), named by question and not only by score.</summary>
public sealed class RunComparisonTests
{
    [Fact]
    public void Every_question_is_in_one_group_only()
    {
        var comparison = RunComparison.Of(
            Run([Question("a", 0), Question("b", 1), Question("c", 0), Question("d", 1), Question("e", 1)]),
            Run([Question("a", 1), Question("b", 0), Question("c", 0), Question("d", 1), Question("f", 0)]));

        Assert.Equal("a", Assert.Single(comparison.Better).Second.Key);
        Assert.Equal("b", Assert.Single(comparison.Worse).Second.Key);
        Assert.Equal("c", Assert.Single(comparison.StillWrong).Second.Key);
        Assert.Equal("d", Assert.Single(comparison.StillRight).Second.Key);
        Assert.Equal("e", Assert.Single(comparison.OnlyInFirst).Key);
        Assert.Equal("f", Assert.Single(comparison.OnlyInSecond).Key);
    }

    [Theory]
    [InlineData(1, 1, 3, 3, "same")]
    [InlineData(1, 1, 2, 3, "worse")]
    [InlineData(0, 1, 1, 3, "better")]
    [InlineData(1, 3, 2, 6, "same")]
    [InlineData(2, 3, 3, 3, "better")]
    public void Runs_with_another_number_of_rounds_are_compared_by_share(int right, int asked, int rightNow, int askedNow, string expected)
    {
        var comparison = RunComparison.Of(Run([Question("a", right, asked)]), Run([Question("a", rightNow, askedNow)]));

        Assert.Equal(expected, comparison.Better.Count > 0 ? "better" : comparison.Worse.Count > 0 ? "worse" : "same");
    }

    [Fact]
    public void Only_what_the_two_were_answered_with_differently_is_named()
    {
        var comparison = RunComparison.Of(
            Run([], ("model", "llama3.1:8b"), ("prompts", "p1"), ("rounds", "3")), Run([], ("model", "llama3.1:8b"), ("prompts", "p2"), ("build", "b")));

        Assert.Equal([new("prompts", "p1", "p2"), new("rounds", "3", "-"), new("build", "-", "b")], comparison.Differences);
    }

    [Fact]
    public void A_score_counts_every_answer()
    {
        var run = Run([Question("a", 2, 3), Question("b", 3, 3)]);

        Assert.Equal((5, 6), (run.Right, run.Asked));
    }

    private static ScoredRun Run(IReadOnlyList<ScoredQuestion> questions, params (string Name, string Value)[] setup) =>
        new("run", DateTimeOffset.UnixEpoch, setup.ToDictionary(part => part.Name, part => part.Value), questions);

    private static ScoredQuestion Question(string key, int right, int asked = 1) => new(key, $"{key}?", right, asked, [], null);
}
