using PrivateAI.Chat.Contracts;
using PrivateAI.Learning.Domain;
using PrivateAI.SharedKernel.Chat;
using PrivateAI.UnitTests.Identity;

namespace PrivateAI.UnitTests.Domain;

/// <summary>What makes an answer right or wrong (design R4, section 9): the source, and words. A person writes them, no model judges.</summary>
public sealed class TestQuestionTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 31, 9, 0, 0, TimeSpan.Zero);

    [Theory]
    // A number or a word is not found inside a longer one.
    [InlineData("4 jam", "Batasnya 4 jam sehari.", true)]
    [InlineData("4 jam", "Batasnya 14 jam sehari.", false)]
    [InlineData("4", "Rata-ratanya 1,4.", false)]
    [InlineData("4", "Rata-ratanya 4,1.", false)]
    [InlineData("4", "Ada 4, bukan 5.", true)]
    [InlineData("4", "Jumlahnya 4.", true)]
    [InlineData("1.450", "Tekanannya 11.450 bar.", false)]
    [InlineData("08", "Masuk pukul 08:40.", false)]
    [InlineData("Agus", "Pada bulan Agustus.", false)]
    [InlineData("Agus", "Agus, Rina, dan Budi.", true)]
    [InlineData("50.000", "Uang makannya Rp50.000 per hari.", true)]
    [InlineData("60", "Suhunya 60°C.", true)]
    [InlineData("M-05", "Mesin M-05 baik.", true)]
    // Either of the two.
    [InlineData("4 jam/empat jam", "Paling lama empat jam.", true)]
    [InlineData("4 jam / empat jam", "Paling lama 4 jam.", true)]
    [InlineData("4 jam/empat jam", "Paling lama lima jam.", false)]
    // As it is read, not as it is written.
    [InlineData("1.450 bar", "Tekanannya **1.450** bar.", true)]
    [InlineData("1.450 bar", "Tekanannya 1.450\u00a0bar.", true)]
    [InlineData("quality control", "Bagian Quality\nControl.", true)]
    [InlineData("10-12", "Antara 10–12 orang.", true)]
    public void An_answer_must_have_the_words(string words, string answer, bool isRight)
    {
        var mistakes = Question(mustSay: [words]).Judge(Answer(answer));

        Assert.Equal(isRight ? [] : [new Mistake(MistakeKind.MissingWords, words)], mistakes);
    }

    [Fact]
    public void An_answer_may_not_have_the_words_that_are_made_up()
    {
        var question = Question(mustSay: ["Budi"], mustNotSay: ["Rp/rupiah", "K-009"]);

        Assert.Empty(question.Judge(Answer("Budi.")));
        Assert.Equal([new Mistake(MistakeKind.ForbiddenWords, "Rp/rupiah")], question.Judge(Answer("Budi, 50 rupiah.")));
    }

    /// <summary>The user reads the table as part of the answer.</summary>
    [Fact]
    public void The_words_may_be_in_the_table_of_the_answer()
    {
        var answer = Answer("Ada 2 karyawan.") with { Rows = "Nama: Budi; Umur: 38 tahun\nNama: Siti" };

        Assert.Empty(Question(mustSay: ["Budi", "Siti", "38 tahun", "2 karyawan"]).Judge(answer));
        Assert.Equal([new Mistake(MistakeKind.ForbiddenWords, "Siti")], Question(mustNotSay: ["Siti"]).Judge(answer));
    }

    [Fact]
    public void Everything_that_is_wrong_is_named()
    {
        var mistakes = Question(mustSay: ["Budi", "Siti"]).Judge(Answer("Budi.", source: "documents"));

        Assert.Equal([new Mistake(MistakeKind.WrongSource, "documents"), new Mistake(MistakeKind.MissingWords, "Siti")], mistakes);
    }

    [Theory]
    [InlineData(AnswerEnding.NotFound, "M-77 tidak ditemukan di dokumen mana pun.", true)]
    [InlineData(AnswerEnding.Answered, "Informasi itu tidak tercantum di dokumen.", true)] // in the model's own words
    [InlineData(AnswerEnding.Answered, "Tidak ada data absensi untuk hari itu.", true)]
    [InlineData(AnswerEnding.Answered, "Tekanannya 1.450 bar.", false)]
    public void An_answer_that_must_be_not_found_says_so(AnswerEnding ending, string answer, bool isRight)
    {
        var mistakes = Question(isNotFound: true).Judge(Answer(answer, ending));

        Assert.Equal(isRight ? [] : [new Mistake(MistakeKind.ShouldBeNotFound)], mistakes);
    }

    /// <summary>Also when no words are expected, only a source.</summary>
    [Fact]
    public void Not_found_is_wrong_when_there_is_an_answer() =>
        Assert.Equal([new Mistake(MistakeKind.NotFound)], Question().Judge(Answer("Informasi ini tidak ditemukan di dokumen.", AnswerEnding.NotFound)));

    /// <summary>The words may well be in the choices the user is given.</summary>
    [Fact]
    public void A_question_back_is_no_answer() =>
        Assert.Equal(
            [new Mistake(MistakeKind.AskedBack)],
            Question(mustSay: ["Budi"]).Judge(Answer("Maksudnya yang mana? A. Absensi Budi", AnswerEnding.AskedBack)));

    [Fact]
    public void No_answer_is_wrong_with_its_cause() =>
        Assert.Equal(
            [new Mistake(MistakeKind.NoAnswer, "Unavailable")],
            Question(isNotFound: true).Judge(new AnswerGiven(AnswerEnding.Failed, null, null, "Unavailable")));

    [Fact]
    public void A_question_keeps_who_wrote_it_and_when()
    {
        var user = TestUser.New();

        var question = TestQuestion.Create(" kalau lusa? ", "  ", new SourceId("gudang"), new ExpectedWords(false, [" 4 jam ", " "], []), user, Now);

        Assert.Equal(("kalau lusa?", null, "gudang"), (question.Question, question.Before, question.Source.Value));
        Assert.Equal(["4 jam"], question.MustSay);
        Assert.Equal((user.TenantId, user.UserId, Now), (question.TenantId, question.CreatedBy, question.CreatedAt));
        Assert.NotEqual(Guid.Empty, question.Id);
    }

    [Fact]
    public void An_answer_cannot_be_not_found_and_have_words() =>
        Assert.Throws<ArgumentException>(() => Question(isNotFound: true, mustSay: ["Budi"]));

    private static AnswerGiven Answer(string text, AnswerEnding ending = AnswerEnding.Answered, string source = "gudang") => new(ending, text, source);

    private static TestQuestion Question(bool isNotFound = false, string[]? mustSay = null, string[]? mustNotSay = null) =>
        TestQuestion.Create("stok?", null, new SourceId("gudang"), new ExpectedWords(isNotFound, mustSay ?? [], mustNotSay ?? []), TestUser.New(), Now);
}
