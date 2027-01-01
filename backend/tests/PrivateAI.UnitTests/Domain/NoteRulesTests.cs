using PrivateAI.Memory.Domain;

namespace PrivateAI.UnitTests.Domain;

public sealed class NoteRulesTests
{
    [Theory]
    [InlineData("aku kerja di bagian Gudang, shift malam")]
    [InlineData("password kantor diganti tiap 90 hari")]
    [InlineData("kunci gudang ada di Pak Budi")]
    [InlineData("token listrik kantor dibeli Bu Ratna tiap bulan")]
    [InlineData("audit ISO 9001 tanggal 14 Maret 2027")]
    [InlineData("pin jaket proyek warnanya merah")]
    [InlineData("mesin M-05 dibeli tahun 2019, nomor serinya SN-2019-0005")]
    public void What_a_user_says_about_their_work_can_be_remembered(string text) => Assert.Null(NoteRules.ProblemOf(text));

    [Theory]
    [InlineData("password wifi kantor: gudang-aman")]
    [InlineData("password wifi Gudang2027")]
    [InlineData("kata sandiku adalah melati")]
    [InlineData("PIN ATM-ku 482913")]
    [InlineData("otp nya 4821")]
    [InlineData("api key vendor = abc")]
    [InlineData("pakai sk-test-aaaaaaaaaaaaaaaa buat tes")]
    [InlineData("-----BEGIN PRIVATE KEY-----")]
    [InlineData("ini dia Zx81kQpLm20aBcDeFgHiJkLmNo")]
    public void A_password_a_token_or_a_key_cannot(string text) => Assert.Equal(NoteProblem.Secret, NoteRules.ProblemOf(text));

    [Fact]
    public void Neither_can_nothing_or_a_whole_story()
    {
        Assert.Equal(NoteProblem.Empty, NoteRules.ProblemOf(null));
        Assert.Equal(NoteProblem.Empty, NoteRules.ProblemOf(" \n "));
        Assert.Null(NoteRules.ProblemOf(new string('a', MemoryNote.MaxTextLength)));
        Assert.Equal(NoteProblem.TooLong, NoteRules.ProblemOf(new string('a', MemoryNote.MaxTextLength + 1)));
    }
}
