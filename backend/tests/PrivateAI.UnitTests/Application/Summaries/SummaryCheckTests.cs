using PrivateAI.Chat.Application.Summaries;
using PrivateAI.SharedKernel.Chat;

namespace PrivateAI.UnitTests.Application.Summaries;

/// <summary>What code can tell about a summary without understanding it: whether its numbers and codes were said at all.</summary>
public sealed class SummaryCheckTests
{
    private const string Said = "Pengguna: PC untuk AI, anggaran Rp 20.000.000, untuk mesin M-05\nAsisten: RTX 4070 Ti dengan 16 GB, sekitar empat bulan lagi.";

    [Theory]
    [InlineData("- PC untuk AI, anggaran 20 juta\n- Disarankan RTX 4070 Ti 16GB")]
    [InlineData("- Mesin M-05, menunggu 4 bulan")]
    [InlineData("1. PC untuk AI\n2. Disarankan RTX 4070 Ti")]
    [InlineData("- Salah satu pilihannya RTX 4070 Ti")]
    public void A_summary_that_only_repeats_is_right(string summary) => Assert.Empty(SummaryCheck.Problems(summary, [Said]));

    [Theory]
    [InlineData("- Anggaran 25 juta", "25")]
    [InlineData("- RTX 4080", "4080")]
    [InlineData("- Menunggu enam bulan", "enam")]
    public void A_number_nobody_said_is_a_problem(string summary, string number)
    {
        var problem = Assert.Single(SummaryCheck.Problems(summary, [Said]));

        Assert.Equal(SummaryProblemKind.MadeUpNumber, problem.Kind);
        Assert.Contains($"\"{number}\"", problem.Clause, StringComparison.Ordinal);
    }

    /// <summary>Its number was said, but of something else.</summary>
    [Fact]
    public void A_code_nobody_said_is_a_problem()
    {
        var problem = Assert.Single(SummaryCheck.Problems("- Mesin B-05", [Said]));

        Assert.Equal(SummaryProblemKind.MadeUpCode, problem.Kind);
        Assert.Contains("\"B-05\"", problem.Clause, StringComparison.Ordinal);
    }

    [Fact]
    public void A_summary_may_repeat_the_one_before_it() =>
        Assert.Empty(SummaryCheck.Problems("- Mesin B-09, 31 kali", [Said, "- Mesin B-09 berhenti 31 kali"]));

    [Fact]
    public void A_summary_that_is_too_long_loses_its_last_lines()
    {
        var lines = Enumerable.Range(1, 40).Select(number => $"- Mesin nomor {number} sering macet").ToList();

        var kept = SummaryCheck.Fitting($"\n{string.Join('\n', lines)}\n").Split('\n');

        Assert.InRange(kept.Length, 10, 39);
        Assert.Equal(lines.Take(kept.Length), kept);
        Assert.InRange(TokenEstimate.Of(string.Join('\n', kept)), 270, SummaryNotes.MaxTokens);
        Assert.Equal("- Mesin M-05", SummaryCheck.Fitting(" - Mesin M-05 \n"));
    }

    [Theory]
    [InlineData("")]
    [InlineData(" \n ")]
    public void A_summary_that_says_nothing_is_a_problem(string summary) =>
        Assert.Equal(SummaryProblemKind.Empty, Assert.Single(SummaryCheck.Problems(summary, [Said])).Kind);
}
