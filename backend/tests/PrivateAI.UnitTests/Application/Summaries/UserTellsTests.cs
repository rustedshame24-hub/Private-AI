using PrivateAI.Chat.Application.Summaries;

namespace PrivateAI.UnitTests.Application.Summaries;

/// <summary>Which messages the model reads for a summary. One too many costs a few seconds; one too few loses a fact.</summary>
public sealed class UserTellsTests
{
    [Theory]
    [InlineData("Aku mau rakit PC untuk AI")]
    [InlineData("Operator kami kelelahan. Ada pola yang lebih sehat?")]
    [InlineData("Berapa lama anggaranku cukup?")]
    [InlineData("Anggaran pelatihan tahun ini 50 juta.")]
    [InlineData("Mesin M-17 kenapa sering macet?")]
    [InlineData("Presentasinya hari Senin")]
    [InlineData("Jelaskan ke saya dengan singkat")]
    [InlineData("Is our budget enough?")]
    public void A_message_that_may_tell_something_is_read(string message) => Assert.True(UserTells.Something(message));

    [Theory]
    [InlineData("Jelaskan konsep 5S dengan contoh.")]
    [InlineData("Tolong jelaskan beda preventive dan predictive maintenance")]
    [InlineData("Apa itu ISO 9001?")]
    [InlineData("Kenapa stok di sistem sering berbeda dengan stok di rak?")]
    [InlineData("What is OEE?")]
    public void A_question_about_anything_else_is_not(string message) => Assert.False(UserTells.Something(message));
}
