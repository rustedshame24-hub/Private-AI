using PrivateAI.SharedKernel.Questions;

namespace PrivateAI.UnitTests.Application.Querying;

public sealed class SmallTalkTests
{
    [Theory]
    [InlineData("halo")]
    [InlineData("Halo, selamat pagi!")]
    [InlineData("pagi pak")]
    [InlineData("assalamualaikum")]
    [InlineData("terima kasih banyak ya")]
    [InlineData("oke makasih infonya")]
    [InlineData("sip, thanks")]
    [InlineData("oke")]
    [InlineData("hi there")]
    public void A_greeting_or_thanks_asks_for_nothing(string message) => Assert.True(SmallTalk.Is(message));

    [Theory]
    [InlineData("halo, cuti tahunan berapa hari ?")]
    [InlineData("makasih, kalau karyawan kontrak ?")]
    [InlineData("shift pagi mulai jam berapa ?")]
    [InlineData("shift malam ?")]
    [InlineData("yang pagi")]
    [InlineData("pagi ?")] // "siang ?" after a question about shifts
    [InlineData("cuti")]
    [InlineData("M-08")]
    [InlineData("???")]
    public void One_word_about_something_makes_it_a_question(string message) => Assert.False(SmallTalk.Is(message));

    [Theory]
    [InlineData("makasih, sangat membantu", true)]
    [InlineData("terima kasih atas laporannya", true)]
    [InlineData("siapa yang terima barang ?", false)]
    public void Thanks_are_recognised_in_a_longer_message(string message, bool thanks) =>
        Assert.Equal(thanks, SmallTalk.SaysThanks(new QuestionText(message)));
}
