using PrivateAI.SharedKernel.Tables;

namespace PrivateAI.UnitTests.SharedKernel.Tables;

/// <summary>Whether the user wants a table or not; a word alone says it, so the model has no part in it.</summary>
public sealed class TableWordsTests
{
    [Theory]
    [InlineData("bikin tabel dong")]
    [InlineData("jadikan tabel")]
    [InlineData("tabelnya mana?")]
    [InlineData("pesanan rak A dalam bentuk table")]
    [InlineData("bukan grafik, tabel aja")]
    [InlineData("jangan pakai grafik, pakai tabel")]
    public void A_table_is_asked_for(string text) => Assert.True(TableWords.Asked(text));

    [Theory]
    [InlineData("jangan pakai tabel")]
    [InlineData("gak usah pake tabel ya")]
    [InlineData("pesanan rak A tanpa tabel")]
    [InlineData("jgn dalam bentuk tabel")]
    [InlineData("tidak perlu tabelnya")]
    public void A_table_is_refused(string text) => Assert.False(TableWords.Asked(text));

    [Theory]
    [InlineData("pesanan rak A")]
    [InlineData("grafik pesanan per rak")]
    [InlineData("meja dan kursi apa saja yang ada?")]
    public void Nothing_is_said_about_a_table(string text) => Assert.Null(TableWords.Asked(text));
}
