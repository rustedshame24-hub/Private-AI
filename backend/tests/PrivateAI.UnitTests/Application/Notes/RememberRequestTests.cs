using PrivateAI.Memory.Application;
using PrivateAI.QualityTests.Chat;
using PrivateAI.TestSupport;

namespace PrivateAI.UnitTests.Application.Notes;

/// <summary>What is taken for "remember this" is saved at once, so it has to be meant.</summary>
public sealed class RememberRequestTests
{
    [Theory]
    [InlineData("Ingat ini: aku di bagian Gudang", "aku di bagian Gudang")]
    [InlineData("ingat ini aku di bagian Gudang.", "aku di bagian Gudang")]
    [InlineData("tolong ingat ya, aku alergi kacang", "aku alergi kacang")]
    [InlineData("inget ya aku alergi kacang", "aku alergi kacang")]
    [InlineData("tolong diingat ya: rapat produksi tiap Senin jam 8", "rapat produksi tiap Senin jam 8")]
    [InlineData("ingat: kita pilih RTX 4070 Ti", "kita pilih RTX 4070 Ti")]
    [InlineData("catat ini, anggaran PC AI 25 juta ya", "anggaran PC AI 25 juta")]
    [InlineData("catat: label rak pakai QR", "label rak pakai QR")]
    [InlineData("ingat bahwa audit ISO tanggal 14 Maret", "audit ISO tanggal 14 Maret")]
    [InlineData("inget kalau aku lebih suka jawaban singkat", "aku lebih suka jawaban singkat")]
    [InlineData("ingat aku vegetarian", "aku vegetarian")]
    [InlineData("oke, ingat ini baik-baik: jangan pakai emoji", "jangan pakai emoji")]
    [InlineData("aku alergi kacang, tolong diingat ya", "aku alergi kacang")]
    [InlineData("Anggaranku 20 juta. Ingat ya!", "Anggaranku 20 juta")]
    [InlineData("simpan ini: nomor mesin baru M-09", "nomor mesin baru M-09")]
    [InlineData("remember this: I work night shifts", "I work night shifts")]
    [InlineData("remember that I work night shifts", "I work night shifts")]
    [InlineData("ingat ini: siapa cepat dia dapat, itu motto regu kami", "siapa cepat dia dapat, itu motto regu kami")]
    [InlineData("ingat ini: kemarin kita pilih genset 125 kVA", "kemarin kita pilih genset 125 kVA")]
    public void What_the_user_wants_remembered_is_taken_in_their_own_words(string message, string text) =>
        Assert.Equal(new Remember(text, AlsoAsks: false), RememberRequest.Read(message));

    [Theory]
    [InlineData("ingat ini")]
    [InlineData("ingat ini ya")]
    [InlineData("tolong diingat ya")]
    [InlineData("catat ini:")]
    public void Without_a_what_it_is_empty(string message) => Assert.Equal(new Remember("", AlsoAsks: false), RememberRequest.Read(message));

    [Fact]
    public void A_question_behind_it_is_not_remembered() =>
        Assert.Equal(new Remember("aku di bagian Gudang", AlsoAsks: true), RememberRequest.Read("Ingat ini: aku di bagian Gudang. Siapa yang telat kemarin?"));

    [Theory]
    [InlineData("ingat nggak, dulu kita bahas genset?")]
    [InlineData("ingat nggak waktu kita bahas listrik pabrik, akhirnya pilih solar apa gas?")]
    [InlineData("kamu masih ingat ya?")]
    [InlineData("kamu ingat namaku")]
    [InlineData("ingat aku nggak")]
    [InlineData("ingat kita bahas apa kemarin")]
    [InlineData("ingat kan aku pernah cerita soal kompresor")]
    [InlineData("ingat ini nggak?")]
    [InlineData("ingat ini: anggaranku berapa?")]
    [InlineData("ingatkan saya besok jam 8")]
    [InlineData("ingetin aku bayar listrik")]
    [InlineData("apa yang kamu ingat tentang aku?")]
    [InlineData("catatan rapat kemarin apa isinya?")]
    [InlineData("catat kehadiran hari ini gimana caranya?")]
    [InlineData("simpan di mana laporan bulanan?")]
    [InlineData("cara mengingat nama orang")]
    [InlineData("ringkas catatan ini: rapat dimulai jam 9")]
    [InlineData("aku sudah ingat, makasih")]
    [InlineData("ingat")]
    public void Anything_else_is_not(string message) => Assert.Null(RememberRequest.Read(message));

    [Theory]
    [InlineData("apa yang kamu ingat tentang aku?")]
    [InlineData("Apa aja yang kamu tahu soal saya")]
    [InlineData("kamu ingat apa aja tentang aku?")]
    [InlineData("apa aja catatanku?")]
    [InlineData("tampilkan ingatanmu tentang aku")]
    [InlineData("isi ingatanmu apa aja?")]
    [InlineData("what do you remember about me?")]
    public void What_is_remembered_about_the_user_can_be_asked(string message) => Assert.True(NotesQuestion.Is(message));

    [Theory]
    [InlineData("kamu ingat namaku?")]
    [InlineData("apa yang kamu ingat soal genset kemarin?")]
    [InlineData("apa yang kamu tahu tentang mesin M-05?")]
    [InlineData("apa aja catatan rapat kemarin?")]
    [InlineData("apa yang HR tahu tentang aku?")]
    [InlineData("ingat ini: aku di bagian Gudang")]
    public void One_thing_or_something_else_is_not_that(string message) => Assert.False(NotesQuestion.Is(message));

    /// <summary>No question of the tests for the picker, and none about an earlier conversation, is ever saved.</summary>
    [Fact]
    public void None_of_the_questions_that_are_measured_is()
    {
        var questions = AnswerSourcePickerDataset.Cases.Select(question => question.Message)
            .Concat(ContextConversations.All.SelectMany(conversation => conversation.Messages).Select(message => message.Text))
            .Concat(EarlierConversationsDataset.All.Concat(EarlierConversationsDataset.Pasted).SelectMany(earlier => earlier.Asked))
            .Concat(EarlierConversationsDataset.NeverDiscussed.Select(question => question.Asked))
            .Concat(EarlierConversationsDataset.AboutOtherThings.Select(question => question.Asked))
            .ToList();

        Assert.True(questions.Count > 300, $"Only {questions.Count} questions.");
        Assert.DoesNotContain(questions, question => RememberRequest.Read(question) is not null || NotesQuestion.Is(question));
    }
}
