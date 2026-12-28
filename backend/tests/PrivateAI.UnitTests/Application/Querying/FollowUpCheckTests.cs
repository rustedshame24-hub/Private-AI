using PrivateAI.SharedKernel.Tools;
using PrivateAI.Sources.Querying;

namespace PrivateAI.UnitTests.Application.Querying;

/// <summary>
/// What a rewritten follow-up must keep whatever the data is (design R2b, section 7): the numbers, names, months, period
/// and chart the user wrote, and no other period than the one an earlier question had.
/// </summary>
public sealed class FollowUpCheckTests
{
    // Thursday 24 December 2026.
    private static readonly DateOnly Today = new(2026, 12, 24);

    [Theory]
    [InlineData("pesanan rak R-07 bulan ini", "kalau R-12?", "pesanan rak R-12 bulan ini")]
    [InlineData("pesanan rak R-07 bulan ini", "bikin pie", "bikin pie pesanan rak R-07 bulan ini")]
    [InlineData("pesanan rak R-07 bulan ini", "bikin pie", "buatkan diagram lingkaran pesanan rak R-07 bulan ini")]
    [InlineData("pesanan rak R-07 bulan ini", "bikin pie", "bikin pie pesanan rak R-07 Desember 2026")] // the same days
    [InlineData("pesanan rak R-07 bulan ini", "bikin grafik", "bikin bar chart pesanan rak R-07 bulan ini")]
    [InlineData("pesanan rak R-07 bulan ini", "kalau bulan lalu?", "pesanan rak R-07 bulan lalu")]
    [InlineData("pesanan rak R-07 bulan ini", "kalau bulan lalu?", "pesanan rak R-07 November 2026")]
    [InlineData("pesanan rak R-07 bulan ini", "kalau nov?", "pesanan rak R-07 November 2026")]
    [InlineData("pesanan rak R-07 bulan ini", "kalau Garut?", "pesanan rak R-07 di garut bulan ini")]
    [InlineData("pesanan mana yang tertunda?", "yang nilainya di atas 500 aja", "pesanan mana yang tertunda yang nilainya di atas 500?")]
    [InlineData("pesanan mana yang tertunda?", "rak mana yang penuh?", "rak mana yang penuh?")]
    [InlineData("pesanan mana yang tertunda?", "yang prioritas tinggi aja", "pesanan mana yang tertunda dengan prioritas tinggi?")]
    public void A_rewrite_that_keeps_what_the_user_wrote_has_no_problems(string earlier, string message, string rewritten) =>
        Assert.Empty(Problems(earlier, message, rewritten));

    [Theory]
    [InlineData("pesanan rak R-07 bulan ini", "kalau R-12?", "pesanan rak R-07 bulan ini", "it lost \"R-12\" of the last message")]
    [InlineData("pesanan rak R-07 bulan ini", "5 teratas dong", "pesanan teratas rak R-07 bulan ini", "it lost \"5\" of the last message")]
    [InlineData("pesanan rak R-07 bulan ini", "kalau Garut?", "pesanan rak R-07 bulan ini", "it lost \"Garut\" of the last message")]
    [InlineData("pesanan rak R-07 bulan ini", "bikin pie", "pesanan rak R-07 bulan ini", "it lost \"pie\" of the last message")]
    [InlineData("pesanan rak R-07 bulan ini", "diagram lingkaran dong", "bikin grafik pesanan rak R-07 bulan ini", "it lost \"lingkaran\" of the last message")]
    [InlineData("pesanan rak R-07 bulan ini", "jadikan grafik", "pesanan rak R-07 bulan ini", "it lost \"grafik\" of the last message")]
    [InlineData("pesanan rak R-07 bulan ini", "sejak oktober", "pesanan rak R-07 sejak November", "it lost \"oktober\" of the last message")]
    public void What_the_user_wrote_and_the_rewrite_lost_is_named(string earlier, string message, string rewritten, string problem) =>
        Assert.Equal([problem], Problems(earlier, message, rewritten));

    [Theory]
    [InlineData("kalau bulan lalu?", "pesanan rak R-07 bulan ini")]
    [InlineData("kalau bulan lalu?", "pesanan rak R-07")]
    [InlineData("kalau minggu ini?", "pesanan rak R-07 Desember 2026")]
    public void The_period_of_the_message_must_be_in_the_rewrite(string message, string rewritten) =>
        Assert.Equal(["it does not keep the period the last message names"], Problems("pesanan rak R-07 bulan ini", message, rewritten));

    [Theory]
    [InlineData("pesanan rak R-07 tanggal 1 sampai 5 Desember 2026", "bikin pie", "bikin pie pesanan rak R-07 Desember 2026")]
    [InlineData("pesanan rak R-07 tanggal 1 sampai 5 Desember 2026", "bikin pie", "bikin pie pesanan rak R-07 bulan ini")]
    [InlineData("pesanan rak R-07 minggu lalu", "kalau rak R-12?", "pesanan rak R-12 bulan lalu")]
    public void Without_a_period_in_the_message_the_rewrite_may_only_have_the_period_of_an_earlier_question(
        string earlier, string message, string rewritten) =>
        Assert.Equal(
            ["it changes the period: the last message names none, so the period stays exactly as the earlier message wrote it"],
            Problems(earlier, message, rewritten));

    [Theory]
    [InlineData("pesanan mana yang tertunda?", "yang prioritas tinggi aja", "pesanan yang tertunda prioritas tinggi bulan ini")]
    [InlineData("pesanan per bulan", "bikin grafik", "bikin grafik pesanan per bulan tahun 2026")]
    public void A_period_nobody_wrote_is_a_problem(string earlier, string message, string rewritten) =>
        Assert.Equal(
            ["it names a period, but neither the last message nor an earlier one does: leave the period out"],
            Problems(earlier, message, rewritten));

    [Theory]
    // The code cannot read these, so it cannot say that the rewrite is wrong.
    [InlineData("pesanan rak R-07 dari 1/12/2026 sampai 5/12/2026", "bikin pie", "bikin pie pesanan rak R-07 1 sampai 5 Desember 2026")]
    [InlineData("pesanan rak R-07 minggu pertama Desember", "bikin pie", "bikin pie pesanan rak R-07 minggu pertama Desember")]
    [InlineData("pesanan rak R-07 tanggal 7 Desember 2026", "kalau tanggal 8?", "pesanan rak R-07 tanggal 8 Desember 2026")]
    [InlineData("pesanan rak R-07 tanggal 7 Desember 2026", "kalau besoknya?", "pesanan rak R-07 tanggal 8 Desember 2026")]
    [InlineData("pesanan rak R-07 tanggal 7 Desember 2026", "kalau hari berikutnya?", "pesanan rak R-07 tanggal 8 Desember 2026")]
    [InlineData("pesanan rak R-07 bulan ini", "kalau bulan lalu?", "pesanan rak R-07 dari 1/11/2026 sampai 30/11/2026")]
    public void A_time_the_code_cannot_read_is_left_to_the_model(string earlier, string message, string rewritten) =>
        Assert.Empty(Problems(earlier, message, rewritten));

    [Theory]
    [InlineData("yang di R-12 saja", "yang di R-12 saja")]
    [InlineData("yang prioritas tinggi aja", "Yang prioritas tinggi aja.")]
    [InlineData("yng prioritas tinggi", "yng prioritas tinggi")]
    [InlineData("kalau bulan lalu?", "Kalau bulan lalu?")]
    [InlineData("kalo Garut?", "kalo Garut?")]
    [InlineData("bagaimana dengan Garut?", "bagaimana dengan Garut?")]
    [InlineData("gimana kalo bulan lalu", "gimana kalo bulan lalu?")]
    public void A_message_that_only_continues_the_earlier_question_may_not_come_back_unchanged(string message, string rewritten) =>
        Assert.Equal(
            ["it is the last message unchanged, but that message only continues the earlier one: add what the earlier message asks about, with its conditions"],
            Problems("pesanan mana yang tertunda?", message, rewritten));

    [Theory]
    [InlineData("rak mana yang penuh?")]
    [InlineData("pesanan yang tertunda")]
    [InlineData("oke makasih")]
    [InlineData("bagaimana cara bacanya?")]
    [InlineData("bisa bikin grafik apa saja?")]
    public void Any_other_message_may_come_back_unchanged(string message) =>
        Assert.Empty(Problems("pesanan mana yang tertunda?", message, message));

    [Fact]
    public void The_period_may_come_from_any_of_the_earlier_questions()
    {
        var rewrite = new FollowUpRewrite(
            "bikin pie", "bikin pie pesanan rak R-07 minggu lalu", ["pesanan rak R-07 minggu lalu", "pesanan rak R-12 bulan ini"], Today);

        Assert.Empty(FollowUpCheck.Problems(rewrite, past: true));
    }

    [Fact]
    public void A_month_without_a_year_is_the_same_month_in_both()
    {
        // "Januari" asked in December is last January for what has been, and next January for what is still to come.
        var rewrite = new FollowUpRewrite("bikin pie", "bikin pie pesanan Januari", ["pesanan Januari"], Today);

        Assert.Empty(FollowUpCheck.Problems(rewrite, past: true));
        Assert.Empty(FollowUpCheck.Problems(rewrite, past: false));
    }

    [Fact]
    public void Every_problem_is_named_once()
    {
        var problems = Problems("pesanan rak R-07 bulan ini", "pie rak R-12 dan R-12 lagi", "pesanan rak R-07 bulan ini");

        Assert.Equal(["it lost \"R-12\" of the last message", "it lost \"pie\" of the last message"], problems);
    }

    /// <summary>The kind is what the log gets, as the clause has words of the question.</summary>
    [Theory]
    [InlineData("pesanan rak R-07 minggu lalu", "kalau rak R-12?", "pesanan rak R-07 minggu lalu", RewriteProblemKind.LostWords)]
    [InlineData("pesanan rak R-07 minggu lalu", "yang tertunda?", "pesanan rak R-07 minggu lalu yang tertunda", null)]
    [InlineData("pesanan mana yang tertunda?", "kalau yang besar?", "kalau yang besar?", RewriteProblemKind.Unfinished)]
    [InlineData("pesanan rak R-07 minggu lalu", "bikin pie", "bikin pie pesanan rak R-07 bulan ini", RewriteProblemKind.ChangedPeriod)]
    [InlineData("pesanan rak R-07", "bikin pie", "bikin pie pesanan rak R-07 bulan ini", RewriteProblemKind.AddedPeriod)]
    [InlineData("pesanan rak R-07 minggu lalu", "bikin pie bulan ini", "bikin pie pesanan rak R-07 minggu lalu", RewriteProblemKind.LostPeriod)]
    public void A_problem_has_a_kind(string earlier, string message, string rewritten, RewriteProblemKind? kind) =>
        Assert.Equal(
            kind is { } one ? [one] : [],
            FollowUpCheck.Problems(new FollowUpRewrite(message, rewritten, [earlier], Today), past: true).Select(problem => problem.Kind));

    private static List<string> Problems(string earlier, string message, string rewritten) =>
        [.. FollowUpCheck.Problems(new FollowUpRewrite(message, rewritten, [earlier], Today), past: true).Select(problem => problem.Clause)];
}
