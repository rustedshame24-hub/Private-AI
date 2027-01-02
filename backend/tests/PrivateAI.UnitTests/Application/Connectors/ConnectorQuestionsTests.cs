using PrivateAI.SharedKernel.Chat;
using PrivateAI.SharedKernel.Tools;
using PrivateAI.Sources.Connectors;

namespace PrivateAI.UnitTests.Application.Connectors;

/// <summary>
/// Whether a message goes on from the question before it, for a system nobody has code for: orders, on shelves, from suppliers.
/// </summary>
public sealed class ConnectorQuestionsTests
{
    private const string Shelf = "pesanan rak R-07 minggu lalu";

    private static readonly DateOnly Today = new(2026, 12, 24);

    private static readonly ConnectorQuestionWords Words = new(["pesanan", "order", "barang masuk"])
    {
        Fields = ["rak", "pemasok", "status pesanan", "status", "kelompok umur", "umur"],
        AboutEveryone = ["siapa"],
    };

    private readonly ConnectorQuestions _orders = new(Words);
    private readonly ConnectorQuestions _ordersPerPeriod = new(Words with { NeedsPeriod = true });

    // --- It goes on ---

    [Theory]
    [InlineData("yang tertunda aja")]
    [InlineData("yng sudah dikirim apa saja ?")]
    [InlineData("kalau rak R-12?")]
    [InlineData("kalo pemasok Sentosa")]
    [InlineData("bagaimana dengan rak R-12?")]
    [InlineData("gimana kalau bulan ini?")]
    [InlineData("terus yang tertunda?")]
    [InlineData("mksdnya yng tertunda")]
    public void A_message_that_starts_like_this_says_nothing_by_itself(string message) => Assert.Equal(QuestionRelation.FollowUp, Relate(message));

    [Theory]
    [InlineData("pesanan itu dari pemasok mana?")]
    [InlineData("kapan pesanan tersebut dikirim?")]
    [InlineData("daftar pesanannya ?")]
    [InlineData("daftar pesanan nya")]
    [InlineData("barang masuknya apa saja?")]
    [InlineData("chart nya ?")]
    [InlineData("bikin bar chart-nya")]
    [InlineData("bikin line chart-nya")]
    [InlineData("bikin line chart dong")]
    [InlineData("versi grafik garis aja")]
    [InlineData("jadikan batang berdampingan")]
    [InlineData("jumlahnya berapa?")]
    public void A_message_may_point_at_what_was_asked_before(string message) => Assert.Equal(QuestionRelation.FollowUp, Relate(message));

    [Theory]
    [InlineData("dalam chart pie")]
    [InlineData("bikin pie")]
    [InlineData("buatkan grafik batang dong")]
    [InlineData("bikin pie untuk november 2026")]
    [InlineData("per pemasok")]
    [InlineData("tabel per kelompok umur")]
    [InlineData("berdasarkan gudang")]
    [InlineData("bikin jd table saja")] // was asked back: "jd" was taken for a condition
    [InlineData("jdi pie sja")]
    [InlineData("tabel aj dlu")]
    [InlineData("tampilin dulu tabelnya")]
    public void Another_form_of_the_answer_is_no_question_of_its_own(string message) => Assert.Equal(QuestionRelation.FollowUp, Relate(message));

    [Theory]
    [InlineData("siapa saja ?")]
    [InlineData("berapa orang?")]
    [InlineData("apa aja?")]
    [InlineData("smua pemasok")]
    [InlineData("untuk semua rak")]
    [InlineData("bulan November?")]
    [InlineData("siapa saja bulan ini?")]
    public void A_message_without_a_condition_of_its_own_goes_on(string message) => Assert.Equal(QuestionRelation.FollowUp, Relate(message));

    // --- It is new ---

    /// <summary>Whatever the earlier question was about: naming the data is asking about all of it.</summary>
    [Theory]
    [InlineData("pie chart pesanan per rak")]
    [InlineData("bikin pie pesanan")]
    [InlineData("pesanan mana yang tertunda?")]
    [InlineData("semua pesanan")]
    [InlineData("smua status pesanan")]
    [InlineData("barang masuk dari pemasok Sentosa")]
    [InlineData("berapa pesnan yang tertunda?")] // a typing mistake
    [InlineData("pesanan yang jumlahnya lebih dari 10")] // "-nya" points inside the message
    public void A_message_that_names_the_data_is_a_new_question(string message) => Assert.Equal(QuestionRelation.New, Relate(message));

    [Theory]
    [InlineData("siapa yang terlambat bulan ini?")]
    [InlineData("apa yang tertunda sejak Oktober?")]
    [InlineData("mana yang terlambat tanggal 10 sampai 11 Desember 2026?")]
    public void A_message_with_a_period_of_its_own_is_a_new_question(string message) => Assert.Equal(QuestionRelation.New, Relate(message));

    [Theory]
    [InlineData("ada pilihan chart apa aja?")]
    [InlineData("bisa bikin grafik apa saja?")]
    public void What_can_be_asked_is_not_about_the_earlier_question(string message) => Assert.Equal(QuestionRelation.New, Relate(message));

    /// <summary>There is nothing to carry along or to drop, so there is nothing to ask either.</summary>
    [Theory]
    [InlineData("pie chart pesanan per rak")]
    [InlineData("jumlah pesanan per kelompok umur")]
    [InlineData("daftar pesanan semua pemasok")]
    [InlineData("daftar pesanannya")]
    [InlineData("pie status pesanan")]
    [InlineData("kalau per pemasok pie ?")]
    public void After_a_question_about_everything_any_question_is_new(string earlier) =>
        Assert.Equal(QuestionRelation.New, _orders.Relate("mana yang tertunda?", earlier, Today));

    /// <summary>
    /// The code brings the period along when the system cannot be asked without one. When it can, dropping the period would go
    /// unnoticed, so the user is asked.
    /// </summary>
    [Theory]
    [InlineData("pesanan minggu lalu apa saja?")]
    [InlineData("kalau per pemasok bulan lalu pie ?")]
    [InlineData("pesanan sejak Oktober")]
    public void A_period_is_a_condition_unless_the_code_brings_it_along(string earlier)
    {
        Assert.Equal(QuestionRelation.Unclear, _orders.Relate("mana yang tertunda?", earlier, Today));
        Assert.NotEqual(QuestionRelation.Unclear, _ordersPerPeriod.Relate("mana yang tertunda?", earlier, Today));
    }

    // --- It may be either ---

    [Theory]
    [InlineData("mana yang tertunda?")]
    [InlineData("berapa yang terlambat?")]
    [InlineData("apa itu R-07?")]
    [InlineData("tadi pagi ada yang datang?")]
    [InlineData("berapa yang di border?")] // one letter from "order", but no typing mistake
    public void Any_other_message_may_be_either(string message) => Assert.Equal(QuestionRelation.Unclear, Relate(message));

    [Theory]
    [InlineData("pesanan yang tertunda")]
    [InlineData("pesanan rak R-07")]
    [InlineData("pesanan per rak dari pemasok Sentosa")]
    [InlineData("pesanan selain pemasok Sentosa")]
    public void A_condition_of_the_earlier_question_is_what_makes_it_unclear(string earlier) =>
        Assert.Equal(QuestionRelation.Unclear, _orders.Relate("mana yang paling lama?", earlier, Today));

    /// <summary>"Siapa yang memesan?" after a question about one item is about everyone, so the item is not offered again.</summary>
    [Fact]
    public void A_question_about_everyone_does_not_go_on_with_one_code()
    {
        Assert.Equal(QuestionRelation.New, _ordersPerPeriod.Relate("siapa yang memesan?", "pesanan R-07 bulan ini", Today));
        Assert.Equal(QuestionRelation.Unclear, _ordersPerPeriod.Relate("siapa yang memesan?", "pesanan R-07 yang tertunda bulan ini", Today));
        Assert.Equal(QuestionRelation.Unclear, _ordersPerPeriod.Relate("berapa yang dikirim?", "pesanan R-07 bulan ini", Today));
    }

    /// <summary>The user is asked more often, but no condition is carried along unseen.</summary>
    [Fact]
    public void Without_words_for_the_data_a_message_that_names_it_is_unclear()
    {
        var questions = new ConnectorQuestions(new ConnectorQuestionWords([]));

        Assert.Equal(QuestionRelation.Unclear, questions.Relate("pesanan mana yang tertunda?", Shelf, Today));
        Assert.Equal(QuestionRelation.FollowUp, questions.Relate("kalau rak R-12?", Shelf, Today));
        Assert.Equal(QuestionRelation.New, questions.Relate("mana yang tertunda bulan ini?", Shelf, Today));
    }

    // --- The period of the earlier question ---

    [Theory]
    [InlineData("pie chart status pesanan", "pie chart status pesanan minggu lalu")]
    [InlineData("pesanan mana yang tertunda?", "pesanan mana yang tertunda minggu lalu?")]
    [InlineData("berapa hari pesanan tertunda ?", "berapa hari pesanan tertunda minggu lalu?")]
    public void A_new_question_gets_the_period_when_the_system_cannot_be_asked_without_one(string message, string question)
    {
        Assert.Equal(question, _ordersPerPeriod.AsNewQuestion(message, Shelf, Today));
        Assert.Equal(message, _orders.AsNewQuestion(message, Shelf, Today));
    }

    [Theory]
    [InlineData("pesanan bulan ini", Shelf)] // it has its own
    [InlineData("pesanan sejak Oktober", Shelf)]
    [InlineData("pesanan tanggal 8", Shelf)]
    [InlineData("ada pilihan chart apa aja?", Shelf)]
    [InlineData("pie chart status pesanan", "pesanan rak R-07")] // the earlier one has none
    public void Any_other_new_question_stays_as_typed(string message, string earlier) =>
        Assert.Equal(message, _ordersPerPeriod.AsNewQuestion(message, earlier, Today));

    [Fact]
    public void The_period_is_written_as_the_user_wrote_it() =>
        Assert.Equal(
            "pie chart status pesanan bulan November 2026 dan 1 sampai 5 Desember 2026",
            _ordersPerPeriod.AsNewQuestion("pie chart status pesanan", "bandingkan pesanan bulan November 2026 dengan 1-5 Desember 2026", Today));

    /// <summary>The code cannot write it down, and the system cannot be asked without it: only the model can bring it along.</summary>
    [Fact]
    public void A_period_the_code_cannot_read_makes_it_a_follow_up()
    {
        Assert.Equal(QuestionRelation.FollowUp, _ordersPerPeriod.Relate("pie chart status pesanan", "pesanan rak R-07 sejak Oktober", Today));
        Assert.Equal(QuestionRelation.New, _orders.Relate("pie chart status pesanan", "pesanan rak R-07 sejak Oktober", Today));
        Assert.Equal(QuestionRelation.New, _ordersPerPeriod.Relate("pesanan bulan ini", "pesanan rak R-07 sejak Oktober", Today));
    }

    // --- About all of the data ---

    [Theory]
    [InlineData("mana yang tertunda?", Shelf, "mana yang tertunda, dari semua pesanan?")]
    [InlineData("berapa yang tertunda", "barang masuk dari pemasok Sentosa", "berapa yang tertunda, dari semua barang masuk?")]
    [InlineData("mana yang tertunda ? ", "R-07 yang belum dikirim", "mana yang tertunda, dari semua data?")]
    public void The_question_about_everything_uses_the_word_of_the_earlier_one(string message, string earlier, string question) =>
        Assert.Equal(question, _orders.AboutEverything(message, earlier, Today));

    [Fact]
    public void The_question_about_everything_may_have_words_of_its_own_and_gets_the_period()
    {
        var questions = new ConnectorQuestions(Words with { NeedsPeriod = true, Everything = "semua pemasok" });

        Assert.Equal("siapa yang terlambat minggu lalu, dari semua pemasok?", questions.AboutEverything("siapa yang terlambat?", Shelf, Today));
    }

    // --- Completed by code ---

    /// <summary>What the earlier question asked for is left out: its chart, what it counted by, "siapa saja".</summary>
    [Theory]
    [InlineData("mana yang tertunda?", "pesanan rak R-07 minggu lalu", "mana yang tertunda, dari pesanan rak R-07 minggu lalu?")]
    [InlineData("berapa yang mahal ?", "siapa saja pemesan rak R-07?", "berapa yang mahal, dari pemesan rak R-07?")]
    [InlineData("berapa yang mahal?", "pesanan mana saja yang masih tertunda?", "berapa yang mahal, dari pesanan yang masih tertunda?")]
    [InlineData("apa yang paling lama?", "tolong bikin pie chart pesanan per rak dari pemasok Sentosa", "apa yang paling lama, dari pesanan dari pemasok Sentosa?")]
    [InlineData("bikin pie", "pesanan rak R-07 minggu lalu", "bikin pie, dari pesanan rak R-07 minggu lalu?")]
    [InlineData("bikin pie untuk bulan ini", "pesanan rak R-07 minggu lalu", "bikin pie untuk bulan ini, dari pesanan rak R-07?")] // its own period
    [InlineData("siapa yang memesan?", "pesanan R-07 yang tertunda", "siapa yang memesan, dari pesanan yang tertunda?")] // about everyone, not one code
    public void The_code_can_put_the_two_questions_together(string message, string earlier, string question) =>
        Assert.Equal(question, _orders.WithEarlier(message, earlier, Today));

    [Theory]
    [InlineData("kalau rak R-12?", Shelf)] // it may take the place of the rack
    [InlineData("semua rak", Shelf)]
    [InlineData("oke makasih", Shelf)]
    [InlineData("mana yang tertunda?", "siapa saja?")] // nothing to put with it
    public void The_code_does_not_guess_what_was_replaced(string message, string earlier) => Assert.Null(_orders.WithEarlier(message, earlier, Today));

    // --- What a rewrite lost of the earlier question ---

    [Theory]
    [InlineData("mana yang tertunda?", "pesanan mana yang tertunda minggu lalu?", "R-07")] // unclear: the first choice has everything
    [InlineData("bikin pie", "bikin pie pesanan minggu lalu", "R-07")]
    [InlineData("daftar pesanannya ?", "daftar pesanan minggu lalu", "R-07")]
    [InlineData("bikin pie untuk november 2026", "bikin pie pesanan november 2026", "R-07")]
    [InlineData("bikin pie", "bikin pie pesanan rak R-07", "minggu lalu")]
    [InlineData("kalau rak R-12?", "pesanan rak R-12", "minggu lalu")] // the rack is replaced, the period is not
    public void What_still_holds_may_not_be_lost(string message, string rewritten, string lost) =>
        Assert.Equal([new(RewriteProblemKind.LostCondition, $"it lost \"{lost}\" of the earlier message, which still holds")], Lost(message, rewritten, Shelf));

    [Theory]
    [InlineData("bikin pie", "bikin pie pesanan rak r07 minggu lalu")]
    [InlineData("bikin pie", "bikin pie pesanan rak R-07 tanggal 14 sampai 20 Desember 2026")] // the same days
    [InlineData("kalau rak R-12?", "pesanan rak R-12 minggu lalu")]
    [InlineData("kalau bulan ini?", "pesanan rak R-07 bulan ini")]
    [InlineData("semua rak", "pesanan semua rak minggu lalu")] // everything takes the place of the rack
    [InlineData("oke makasih", "oke makasih")]
    public void Nothing_is_missing_when_it_is_there_or_was_replaced(string message, string rewritten) => Assert.Empty(Lost(message, rewritten, Shelf));

    [Theory]
    [InlineData("pesanan pemasok Sentosa yang harganya mahal", "bikin pie", "bikin pie pesanan pemasok Sentosa yang harga mahal")]
    [InlineData("pesanan pemasok Sentosa", "bikin pie", "bikin pie pesanan pemasok Sentossa")] // a typing mistake
    [InlineData("tolong rangkum pesanan yang masih tertunda", "bikin pie", "bikin pie pesanan yang tertunda")]
    [InlineData("pesanan R-07 yang tertunda", "siapa yang memesan?", "siapa yang memesan pesanan yang tertunda?")] // about everyone
    public void A_condition_may_be_written_a_little_differently(string earlier, string message, string rewritten) => Assert.Empty(Lost(message, rewritten, earlier));

    // --- What a message is about ---

    [Theory]
    [InlineData("pesanan mana yang tertunda?", true)]
    [InlineData("ORDER minggu ini", true)]
    [InlineData("barang masuk hari ini", true)]
    [InlineData("pesanannya mana?", false)] // that of the earlier question
    [InlineData("barang apa saja di rak 1?", false)] // half of "barang masuk"
    [InlineData("siapa yang cuti?", false)]
    public void The_data_is_named_by_its_own_words(string message, bool names) => Assert.Equal(names, _orders.NamesData(message));

    private QuestionRelation Relate(string message) => _orders.Relate(message, Shelf, Today);

    private IReadOnlyList<RewriteProblem> Lost(string message, string rewritten, string earlier) =>
        _orders.LostFromEarlier(new FollowUpRewrite(message, rewritten, earlier, Today));
}
