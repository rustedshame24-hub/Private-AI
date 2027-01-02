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
    [InlineData("pesanan rak R-07 per minggu", "bikin grafik garis", "bikin line chart pesanan rak R-07 per minggu")]
    [InlineData("grafik batang pesanan per rak", "jadi berdampingan dong", "grafik batang pesanan per rak berdampingan")]
    [InlineData("pesanan rak R-07 bulan ini", "kalau bulan lalu?", "pesanan rak R-07 bulan lalu")]
    [InlineData("pesanan rak R-07 bulan ini", "kalau bulan lalu?", "pesanan rak R-07 November 2026")]
    [InlineData("pesanan rak R-07 bulan ini", "kalau nov?", "pesanan rak R-07 November 2026")]
    [InlineData("pesanan rak R-07 bulan ini", "kalau Garut?", "pesanan rak R-07 di garut bulan ini")]
    [InlineData("pesanan mana yang tertunda?", "yang nilainya di atas 500 aja", "pesanan mana yang tertunda yang nilainya di atas 500?")]
    [InlineData("pesanan mana yang tertunda?", "rak mana yang penuh?", "rak mana yang penuh dari pesanan yang tertunda?")]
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
    [InlineData("mana yang paling lama?", "Mana yang paling lama?")]
    [InlineData("siapa saja?", "siapa saja?")]
    [InlineData("berapa yang dari Garut?", "berapa yang dari Garut?")]
    [InlineData("dalam chart pie", "dalam chart pie")]
    public void A_message_that_asks_for_something_may_not_come_back_unchanged(string message, string rewritten) =>
        Assert.Equal(
            ["it is the last message unchanged, but that message only continues the earlier one: add what the earlier message asks about, with its conditions"],
            Problems("pesanan mana yang tertunda?", message, rewritten));

    /// <summary>They ask for nothing the earlier question could complete; a question of its own is never rewritten.</summary>
    [Theory]
    [InlineData("oke makasih")]
    [InlineData("terima kasih ya")]
    [InlineData("bagaimana cara bacanya?")]
    public void A_message_that_asks_for_no_data_may_come_back_unchanged(string message) =>
        Assert.Empty(Problems("pesanan mana yang tertunda?", message, message));

    /// <summary>Measured with llama3.1:8b: "yng done apa saja ?" after a pie came back as "pie ... yng done apa saja ?" (3 of 3).</summary>
    [Theory]
    [InlineData("pie pesanan per rak", "yng selesai apa saja ?", "pie pesanan per rak yng selesai apa saja ?", "pie", "apa")]
    [InlineData("grafik pesanan tertunda", "daftarnya", "daftar grafik pesanan tertunda", "grafik", "daftar")]
    [InlineData("pie pesanan per rak", "daftar pesanannya ?", "daftar pesanan per rak", "per rak", "daftar")]
    [InlineData("pesanan Garut berdasarkan umur", "siapa yang tertua?", "siapa pemesan Garut yang tertua berdasarkan umur", "berdasarkan umur", "siapa")]
    public void The_form_of_the_earlier_answer_is_left_out_when_the_message_asks_for_something_else(
        string earlier, string message, string rewritten, string form, string asked) =>
        Assert.Equal(
            [$"it still has the \"{form}\" of the earlier message, while the last message asks \"{asked}\": leave \"{form}\" out"],
            Problems(earlier, message, rewritten));

    [Theory]
    [InlineData("pie pesanan per rak", "kalau bulan lalu?", "pie pesanan per rak bulan lalu")] // it asks for the same pie
    [InlineData("pesanan per rak", "mana yang paling banyak? bikin pie", "pie pesanan per rak yang mana paling banyak")] // it asks for one itself
    [InlineData("jumlah pesanan per rak", "mana yang paling banyak?", "jumlah pesanan per rak, rak mana yang paling banyak?")] // of the shelves
    [InlineData("jumlah pesanan per rak", "siapa yang terbanyak per pemasok?", "siapa yang terbanyak per pemasok di setiap rak?")]
    public void It_may_stay_otherwise(string earlier, string message, string rewritten) => Assert.Empty(Problems(earlier, message, rewritten));

    /// <summary>Measured: "berapa yang lulusan S1?" came back as "siapa saja ... yang lulusan S1?".</summary>
    [Theory]
    [InlineData("siapa yang paling sering?", "berapa pesanan rak R-07 yang paling sering?", "siapa")]
    [InlineData("berapa yang tertunda?", "pesanan rak R-07 mana yang tertunda?", "berapa")]
    [InlineData("kapan dikirim?", "pesanan rak R-07 dikirim?", "kapan")]
    public void What_the_message_asks_may_not_be_lost(string message, string rewritten, string lost) =>
        Assert.Equal([$"it lost \"{lost}\" of the last message"], Problems("pesanan rak R-07", message, rewritten));

    [Theory]
    [InlineData("siapa yang memesan?", "daftar pemesan pesanan rak R-07")]
    [InlineData("berapa yang tertunda?", "jumlah pesanan rak R-07 yang tertunda")]
    public void It_may_be_asked_in_another_word(string message, string rewritten) => Assert.Empty(Problems("pesanan rak R-07", message, rewritten));

    /// <summary>"Maksudnya per rak" corrects what was asked, so what came as a pie comes as a pie again.</summary>
    [Theory]
    [InlineData("pie pesanan per pemasok", "mksdnya per rak yang tertunda", "pesanan per rak yang tertunda", "pie")]
    [InlineData("pie pesanan per pemasok", "kalau per kota?", "pesanan per kota", "pie")]
    [InlineData("diagram lingkaran pesanan", "yang tertunda aja", "pesanan yang tertunda", "lingkaran")]
    [InlineData("grafik pesanan rak R-07", "kalau R-12?", "pesanan rak R-12", "grafik")]
    [InlineData("pie pesanan per kota", "kalau Sentosa saja?", "pie pesanan Sentosa", "per kota")]
    [InlineData("jumlah pesanan berdasarkan pemasok", "yang tertunda aja", "jumlah pesanan yang tertunda", "berdasarkan pemasok")]
    public void The_form_of_the_earlier_answer_stays_when_the_message_only_changes_what_is_in_it(
        string earlier, string message, string rewritten, string form) =>
        Assert.Equal([$"it lost \"{form}\" of the earlier message, which still holds"], Problems(earlier, message, rewritten));

    [Theory]
    [InlineData("pie pesanan per pemasok", "mksdnya per rak yang tertunda", "grafik pesanan per rak yang tertunda")] // still a chart
    [InlineData("pie pesanan per pemasok", "kalau bar?", "bar pesanan per pemasok")]
    [InlineData("pie pesanan per pemasok", "yang tertunda apa saja?", "pesanan apa saja yang tertunda?")] // asked in words
    [InlineData("pie pesanan per pemasok", "tampilkan datanya", "tampilkan data pesanan per pemasok")] // the numbers, not the chart
    [InlineData("pie pesanan per pemasok", "oke makasih", "oke makasih")]
    [InlineData("jumlah pesanan per kota", "kalau per rak?", "jumlah pesanan per rak")]
    [InlineData("jumlah pesanan per kota", "mksdnya perkota yang tertunda", "jumlah pesanan perkota yang tertunda")] // written as one word
    [InlineData("jumlah pesanan per rak", "kalau R-12?", "jumlah pesanan rak R-12")] // one of them: "per rak" would count one shelf
    [InlineData("jumlah pesanan per kota", "yang tertunda siapa saja?", "siapa saja yang pesanannya tertunda?")]
    [InlineData("menurut data pesanan rak R-07", "kalau R-12?", "pesanan rak R-12")]
    public void It_does_not_have_to_otherwise(string earlier, string message, string rewritten) => Assert.Empty(Problems(earlier, message, rewritten));

    /// <summary>The model copied a code of the example in its instructions, and the data had nothing under it.</summary>
    [Theory]
    [InlineData("pesanan bulan ini", "bikin pie", "bikin pie pesanan R-99 bulan ini", "R-99")]
    [InlineData("pesanan rak R-07 bulan ini", "bikin pie", "bikin pie pesanan rak R-99 bulan ini", "R-99")]
    [InlineData("pesanan bulan ini", "yang tertunda?", "pesanan 0098383 yang tertunda bulan ini", "0098383")]
    [InlineData("pesanan bulan ini", "yang tertunda?", "pesanan SO-2025-0134 yang tertunda bulan ini", "SO-2025-0134")]
    public void A_code_nobody_wrote_is_a_problem(string earlier, string message, string rewritten, string code) =>
        Assert.Equal(
            [$"it names \"{code}\", but neither the last message nor an earlier one does: leave \"{code}\" out"],
            Problems(earlier, message, rewritten));

    [Theory]
    [InlineData("pesanan rak r07 bulan ini", "bikin pie", "bikin pie pesanan rak R-07 bulan ini")]
    [InlineData("pesanan rak R-07 bulan ini", "kalau rak 12?", "pesanan rak R-12 bulan ini")]
    [InlineData("pesanan bulan Desember", "bikin pie", "bikin pie pesanan Desember-2026")]
    [InlineData("pesanan bulan Desember", "bikin pie", "bikin pie pesanan 2026-12-01 sampai 2026-12-31")]
    public void A_code_or_a_date_written_in_another_way_is_not(string earlier, string message, string rewritten) =>
        Assert.Empty(Problems(earlier, message, rewritten));

    [Fact]
    public void A_month_without_a_year_is_the_same_month_in_both()
    {
        // "Januari" asked in December is last January for what has been, and next January for what is still to come.
        var rewrite = new FollowUpRewrite("bikin pie", "bikin pie pesanan Januari", "pesanan Januari", Today);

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
    [InlineData("pesanan minggu lalu", "bikin pie", "bikin pie pesanan R-99 minggu lalu", RewriteProblemKind.AddedCondition)]
    [InlineData("pie pesanan per pemasok", "kalau per kota?", "pesanan per kota", RewriteProblemKind.LostCondition)]
    public void A_problem_has_a_kind(string earlier, string message, string rewritten, RewriteProblemKind? kind) =>
        Assert.Equal(
            kind is { } one ? [one] : [],
            FollowUpCheck.Problems(new FollowUpRewrite(message, rewritten, earlier, Today), past: true).Select(problem => problem.Kind));

    private static List<string> Problems(string earlier, string message, string rewritten) =>
        [.. FollowUpCheck.Problems(new FollowUpRewrite(message, rewritten, earlier, Today), past: true).Select(problem => problem.Clause)];
}
