using PrivateAI.Chat.Application.Sources;
using PrivateAI.SharedKernel.Chat;
using PrivateAI.SharedKernel.Questions;

namespace PrivateAI.UnitTests.Application.Sources;

/// <summary>
/// What a message after an answer from the documents is taken for. The second half of each list was written after the rule: 25 of
/// the 27 were right at once, the other two ("terus kalau", "what about") needed one more kind of word.
/// </summary>
public sealed class TextFollowUpsTests
{
    [Theory]
    [InlineData("kalau karyawan kontrak ?")]
    [InlineData("cara mengajukannya gimana ?")]
    [InlineData("brp jam perbaikannya ?")]
    [InlineData("kalau yang 0131 ?")]
    [InlineData("kalau M-08 ?")]
    [InlineData("kalau jam berikutnya ?")]
    [InlineData("brp lama ?")]
    [InlineData("kapan laporannya dikumpulkan ?")]
    [InlineData("kapasitasnya ?")]
    [InlineData("siapa yang boleh melepasnya ?")]
    [InlineData("yang dicatat apa saja ?")]
    [InlineData("M-08 berapa ?")]
    [InlineData("kenapa ?")]
    [InlineData("terus kalau telat lapor gimana ?")]
    [InlineData("batas waktunya kapan ?")]
    [InlineData("dendanya berapa ?")]
    [InlineData("itu berlaku untuk semua ?")]
    [InlineData("kalau lewat tanggal itu ?")]
    [InlineData("yang shift malam gimana ?")]
    [InlineData("berapa lama prosesnya ?")]
    [InlineData("contohnya ?")]
    [InlineData("ringkas jawabannya")]
    [InlineData("what about contract staff?")]
    public void It_goes_on_when_it_does_not_say_what_it_is_about(string message) =>
        Assert.Equal(QuestionRelation.FollowUp, TextFollowUps.Relate(message));

    [Theory]
    [InlineData("siapa yang memperbaiki ?")]
    [InlineData("kapan diisi ?")]
    [InlineData("maksimal berapa jam seminggu ?")]
    [InlineData("cuti berapa hari ?")]
    [InlineData("harus pakai formulir apa ?")]
    [InlineData("boleh diwakilkan ?")]
    [InlineData("di halaman berapa ?")]
    [InlineData("kapan gajian ?")]
    public void One_word_about_something_is_too_little_to_tell(string message) =>
        Assert.Equal(QuestionRelation.Unclear, TextFollowUps.Relate(message));

    [Theory]
    [InlineData("ganti tiap berapa jam?")]
    [InlineData("kapasitasnya ?")]
    [InlineData("yang periksa siapa ?")]
    [InlineData("terus yang dicatat apa saja ?")]
    public void The_model_is_asked_everything_and_answers_the_last_question_only(string message) =>
        Assert.Equal(
            $"oli M-08 apa? {message}\n\n(Answer only the last question: \"{message}\")",
            TextFollowUps.AskedAs($"oli M-08 apa? {message}", $" {message}", SourcePrompts.Documents));

    [Theory]
    [InlineData("kalau M-08?")]
    [InlineData("kalau karyawan kontrak berapa hari ?")]
    [InlineData("yang 0131 ?")]
    [InlineData("yang shift malam gimana ?")]
    [InlineData("what about M-08?")]
    public void A_message_that_puts_something_else_in_the_place_of_what_was_asked_is_asked_as_it_is(string message) =>
        Assert.Equal($"oli M-05 apa? {message}", TextFollowUps.AskedAs($"oli M-05 apa? {message}", message, SourcePrompts.Documents));

    [Theory]
    [InlineData("alarm kebakaran bunyi harus ngapain ?")]
    [InlineData("uang makan dinas berapa ?")]
    [InlineData("kalau alarm kebakaran bunyi harus ngapain ?")]
    [InlineData("kalau lupa kata sandi gimana ?")]
    [InlineData("apa itu LOTO ?")]
    [InlineData("lampu andon kuning artinya apa ?")]
    [InlineData("WO-2026-0131 penyebabnya apa ?")]
    [InlineData("m05 tekanan injeksinya brp ?")]
    [InlineData("jadwal sholat jumat jam berapa ?")]
    [InlineData("cara klaim asuransi kesehatan gimana ?")]
    [InlineData("siapa direktur utama kita ?")]
    [InlineData("mesin M-03 kapasitasnya berapa ?")]
    [InlineData("tolong buatkan surat lamaran kerja")]
    [InlineData("halo")]
    [InlineData("oke")]
    [InlineData("oke makasih ya")]
    [InlineData("terima kasih infonya")]
    [InlineData("bikin pie per departemen")]
    [InlineData("grafiknya mana ?")]
    [InlineData("kamu bisa apa ?")]
    [InlineData("ada pilihan chart apa aja ?")]
    public void A_topic_a_code_or_a_chart_of_its_own_makes_it_a_new_question(string message) =>
        Assert.Equal(QuestionRelation.New, TextFollowUps.Relate(message));
}
