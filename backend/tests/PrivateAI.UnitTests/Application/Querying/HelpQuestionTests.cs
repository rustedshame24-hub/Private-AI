using PrivateAI.SharedKernel.Questions;

namespace PrivateAI.UnitTests.Application.Querying;

/// <summary>Which messages only ask what can be asked, so the help is given without asking the model (design R2b, section 7).</summary>
public sealed class HelpQuestionTests
{
    [Theory]
    [InlineData("ada pilihan chart apa aja?")]
    [InlineData("Ada pilihan grafik apa saja ya")]
    [InlineData("chart apa aja yng tersedia?")]
    [InlineData("grafik apa saja yang bisa kamu buat?")]
    [InlineData("pilihan chartnya?")]
    [InlineData("kamu bisa apa?")]
    [InlineData("bisa tanya apa aja di sini?")]
    [InlineData("apa saja yang bisa ditanyakan?")]
    [InlineData("What can you do?")]
    [InlineData("which charts are available?")]
    public void A_message_that_only_asks_what_there_is_is_a_help_question(string message) => Assert.True(HelpQuestion.Is(message));

    [Theory]
    // They ask for something to be done with the data.
    [InlineData("bikin chart")]
    [InlineData("bisa bikin chart?")]
    [InlineData("bikin pie")]
    [InlineData("buatkan grafiknya dong")]
    // They are about the earlier answer.
    [InlineData("ada apa aja?")]
    [InlineData("yang mana aja?")]
    [InlineData("jenis apa aja?")]
    [InlineData("itu grafik apa?")]
    // One word about the data is enough.
    [InlineData("ada karyawan apa aja?")]
    [InlineData("bisa tampilkan yang sakit apa aja?")]
    [InlineData("chart apa aja yang bisa dibuat untuk K-002?")]
    [InlineData("grafik absensi bulan ini apa aja?")]
    [InlineData("bisa bikin summary jumlah karyawan bedasarkan masa kerja")]
    [InlineData("oke makasih")]
    [InlineData("")]
    public void Any_other_message_is_not(string message) => Assert.False(HelpQuestion.Is(message));
}
