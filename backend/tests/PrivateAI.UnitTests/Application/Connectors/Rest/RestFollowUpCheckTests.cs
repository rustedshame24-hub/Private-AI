using PrivateAI.SharedKernel.Tools;
using PrivateAI.Sources.Connectors.Rest;

namespace PrivateAI.UnitTests.Application.Connectors.Rest;

/// <summary>What a rewritten follow-up may not lose or add, as the connector file says it for its own data.</summary>
public sealed class RestFollowUpCheckTests
{
    private static readonly DateOnly Today = new(2026, 12, 20);

    private static readonly RestConnectorDefinition Orders = OrdersFile.Read();

    [Theory]
    [InlineData("maksudnya yang belum selesai", "pesanan rak A", "belum selesai")]
    [InlineData("yang Tertunda dan terlambat", "pesanan rak A yang tertunda", "terlambat")]
    public void A_word_that_says_which_rows_are_meant_may_not_be_lost(string message, string rewritten, string lost) =>
        Assert.Contains(new RewriteProblem(RewriteProblemKind.LostWords, $"it lost \"{lost}\" of the last message"), Problems(message, rewritten, "pesanan rak A"));

    /// <summary>"selesai" in "belum selesai" is not a word of its own.</summary>
    [Fact]
    public void The_longest_words_are_kept_as_one() =>
        Assert.Empty(Problems("pesanan yang belum selesai di rak B", "pesanan yang belum selesai di rak B", "pesanan rak A"));

    [Theory]
    [InlineData("siapa yang memesan bulan lalu?", "siapa yang memesan B-02 bulan lalu?", "B-02")]
    [InlineData("barang apa saja yang terlambat?", "barang apa saja yang terlambat untuk 0098383?", "0098383")]
    public void A_question_about_everyone_gets_no_code_of_an_earlier_message(string message, string rewritten, string added) =>
        Assert.Contains(
            new RewriteProblem(RewriteProblemKind.AddedCondition, $"it adds the item number \"{added}\" to a question about who: such a question is about everyone"),
            Problems(message, rewritten, "pesanan B-02 dan 0098383"));

    [Theory]
    [InlineData("kalau bulan lalu?", "pesanan B-02 bulan lalu")] // not a question about everyone
    [InlineData("siapa yang memesan B-02?", "siapa yang memesan B-02?")] // the user names it
    [InlineData("siapa yang memesan?", "siapa yang memesan di bulan Desember 2026?")] // a period may be added
    public void A_code_may_be_added_to_any_other_question(string message, string rewritten) =>
        Assert.DoesNotContain(Problems(message, rewritten, "pesanan B-02"), problem => problem.Kind == RewriteProblemKind.AddedCondition);

    /// <summary>The period of an earlier question is often still meant, so the file can turn this check off.</summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void Whether_a_new_question_starts_fresh_is_for_the_file_to_say(bool startsFresh)
    {
        var texts = Orders.Texts with { FollowUp = Orders.Texts.FollowUp with { NewQuestionsStartFresh = startsFresh } };

        var problems = RestFollowUpCheck.Problems(
            Orders with { Texts = texts }, new FollowUpRewrite("berapa order per status?", "berapa order per status di rak A?", ["order apa saja di rak A?"], Today));

        Assert.Equal(startsFresh, problems.Any(problem => problem.Kind == RewriteProblemKind.AddedCondition));
    }

    /// <summary>What was not asked of the file is not checked: no words to keep, and no codes.</summary>
    [Fact]
    public void A_file_without_these_keys_only_has_the_checks_for_any_data() =>
        Assert.Empty(RestFollowUpCheck.Problems(WarehouseFile.Read(), new FollowUpRewrite("siapa yang simpan?", "siapa yang simpan B-02?", ["barang B-02"], Today)));

    private static IReadOnlyList<RewriteProblem> Problems(string message, string rewritten, params string[] earlier) =>
        RestFollowUpCheck.Problems(Orders, new FollowUpRewrite(message, rewritten, earlier, Today));
}
