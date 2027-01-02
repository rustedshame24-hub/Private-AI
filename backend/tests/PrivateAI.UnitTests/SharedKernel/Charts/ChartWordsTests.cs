using PrivateAI.SharedKernel.Charts;

namespace PrivateAI.UnitTests.SharedKernel.Charts;

/// <summary>Which chart a question asks for, read from the user's own words: the model's choice only counts when they name none.</summary>
public sealed class ChartWordsTests
{
    [Theory]
    [InlineData("pie chart status pesanan bulan ini", ChartKind.Pie)]
    [InlineData("grafik lingkaran pesanan per rak", ChartKind.Pie)]
    [InlineData("diagram batang pesanan per rak", ChartKind.Bar)]
    [InlineData("bar chart-nya dong", ChartKind.Bar)]
    [InlineData("grafik garis pesanan per minggu", ChartKind.Line)]
    [InlineData("bikin line chart pesanan per bulan", ChartKind.Line)]
    [InlineData("grafik tren pesanan per bulan", ChartKind.Line)]
    [InlineData("grafik batang tren pesanan per bulan", ChartKind.Bar)]
    [InlineData("grafik batang berdampingan pesanan per rak dan status", ChartKind.GroupedBar)]
    [InlineData("grafik pesanan per rak dan status, statusnya bersebelahan", ChartKind.GroupedBar)]
    [InlineData("grouped bar chart of the orders per shelf", ChartKind.GroupedBar)]
    [InlineData("grafik batang bertumpuk pesanan per rak", ChartKind.Bar)]
    [InlineData("grafik garis pesanan rak A dan B berdampingan", ChartKind.Line)] // lines are in one drawing already
    public void The_kind_is_the_one_the_words_name(string question, ChartKind kind) => Assert.Equal(kind, ChartWords.KindIn(question)?.Kind);

    [Theory]
    [InlineData("ubah pie tadi jadi grafik batang", ChartKind.Bar)]
    [InlineData("grafik batangnya ganti ke garis", ChartKind.Line)]
    [InlineData("yang berdampingan itu jadi bertumpuk", ChartKind.Bar)]
    [InlineData("jadi grafik batang berdampingan", ChartKind.GroupedBar)]
    [InlineData("jangan pie, batang aja", ChartKind.Bar)]
    [InlineData("grafik batang, bukan garis", ChartKind.Bar)]
    public void A_kind_that_is_changed_or_denied_is_not_the_one_asked_for(string question, ChartKind kind) =>
        Assert.Equal(kind, ChartWords.KindIn(question)?.Kind);

    [Theory]
    [InlineData("grafik pesanan per rak")]
    [InlineData("grafik downtime line A")] // the production line
    [InlineData("tren pesanan bulan ini")] // in words
    [InlineData("pie atau batang pesanan per rak")]
    [InlineData("jangan pakai pie")]
    [InlineData("pesanan rak A")]
    public void Without_one_kind_in_the_words_there_is_none(string question) => Assert.Null(ChartWords.KindIn(question));

    [Theory]
    [InlineData("grafik batang berdampingan status per rak", true)]
    [InlineData("grafik pesanan per rak, statusnya bersebelahan", true)]
    [InlineData("stacked bar status per rak", true)]
    [InlineData("status per rak side by side", true)]
    [InlineData("grafik status per rak, jangan bertumpuk", false)]
    [InlineData("grafik batang status per rak", false)]
    public void Bars_of_two_things_are_asked_for_by_how_they_stand(string question, bool ofTwo) => Assert.Equal(ofTwo, ChartWords.IsOfTwo(question));

    [Theory]
    [InlineData("bersebelahan", true)]
    [InlineData("Side by side", true)]
    [InlineData("selesai", false)]
    [InlineData("rak bersebelahan", false)]
    [InlineData("", false)]
    public void A_word_for_how_bars_stand_is_told_from_a_value(string value, bool says) => Assert.Equal(says, ChartWords.SaysHowBarsStand(value));

    [Theory]
    [InlineData("pie", ChartKind.Pie)]
    [InlineData(" Bar ", ChartKind.Bar)]
    [InlineData("bar chart", ChartKind.Bar)]
    [InlineData("grafik", ChartKind.Bar)]
    [InlineData("line", ChartKind.Line)]
    [InlineData("garis", ChartKind.Line)]
    [InlineData("grouped bar", ChartKind.GroupedBar)]
    [InlineData("groupedBar", ChartKind.GroupedBar)]
    public void What_a_model_writes_is_read_too(string written, ChartKind kind) => Assert.Equal(kind, ChartWords.Read(written));

    [Theory]
    [InlineData("scatter")]
    [InlineData("")]
    public void A_kind_there_is_not_is_not_guessed(string written) => Assert.Null(ChartWords.Read(written));

    [Theory]
    [InlineData("grafik garis pesanan per minggu", "bar", "line")]
    [InlineData("grafik batang berdampingan pesanan per rak", "bar", "groupedBar")]
    [InlineData("grafik pesanan per minggu", "line", "line")]
    [InlineData("grafik pesanan per minggu", null, "bar")]
    [InlineData("pie chart status pesanan", null, "pie")]
    [InlineData("pie chart status pesanan", "pie chart", "pie chart")]
    [InlineData("berapa pesanan per minggu?", "bar", "bar")]
    [InlineData("berapa pesanan per minggu?", null, null)]
    [InlineData("stok besi batang per rak", null, null)] // a chart word that is also something else
    [InlineData("jumlah pesanan per rak tanpa grafik", null, null)]
    public void The_users_words_decide_over_the_model(string question, string? given, string? asked) => Assert.Equal(asked, ChartWords.Asked(question, given));

    [Theory]
    [InlineData("buatkan grafiknya", "grafik")]
    [InlineData("grafik pesanan", "grafik")]
    [InlineData("versi garis", "garis")]
    [InlineData("line chart", "line chart")]
    [InlineData("pesanan line A", null)]
    public void The_word_that_asks_for_a_chart_is_found(string text, string? word) => Assert.Equal(word, ChartWords.In(text));
}
