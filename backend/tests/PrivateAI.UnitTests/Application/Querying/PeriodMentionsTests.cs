using System.Globalization;
using PrivateAI.Sources.Querying;

namespace PrivateAI.UnitTests.Application.Querying;

/// <summary>The period a question names, found by code: the model only says that the question has one.</summary>
public sealed class PeriodMentionsTests
{
    // Thursday 24 December 2026.
    private static readonly DateOnly Today = new(2026, 12, 24);

    [Theory]
    [InlineData("jadwal perawatan minggu depan apa saja?", "2026-12-28", "2027-01-03")]
    [InlineData("berapa downtime per mesin bulan ini?", "2026-12-01", "2026-12-31")]
    [InlineData("downtime per bulan tahun ini", "2026-01-01", "2026-12-31")]
    [InlineData("downtime per teknisi bulan November", "2026-11-01", "2026-11-30")]
    [InlineData("pesanan November 2025 dari WO-2026-0136", "2025-11-01", "2025-11-30")]
    [InlineData("pesanan tanggal 7 Desember 2026", "2026-12-07", "2026-12-07")]
    [InlineData("pesanan tanggal 1 sampai 5 Desember 2026 di rak depan", "2026-12-01", "2026-12-05")]
    [InlineData("pesanan 1-5 Des", "2026-12-01", "2026-12-05")]
    [InlineData("pesanan 1 - 5 Desember", "2026-12-01", "2026-12-05")]
    [InlineData("pesanan 2026-12-01 sampai 2026-12-05?", "2026-12-01", "2026-12-05")]
    [InlineData("grafik garis pesanan per bulan dari Oktober sampai Desember 2026", "2026-10-01", "2026-12-31")]
    [InlineData("pesanan dari Oktober sampai Desember", "2026-10-01", "2026-12-31")]
    [InlineData("pesanan per bulan Oktober 2026 - Desember 2026", "2026-10-01", "2026-12-31")]
    [InlineData("pesanan Okt-Des 2026", "2026-10-01", "2026-12-31")]
    [InlineData("pesanan 1 Desember sampai hari ini", "2026-12-01", "2026-12-24")]
    [InlineData("pesanan kemarin", "2026-12-23", "2026-12-23")]
    [InlineData("pesanan terakhir bulan ini", "2026-12-01", "2026-12-31")]
    [InlineData("hari apa pesanan paling banyak bulan ini?", "2026-12-01", "2026-12-31")]
    public void One_period_is_worked_out(string question, string first, string last) =>
        Assert.Equal([(Day(first), Day(last))], Find(question).Periods);

    [Theory]
    [InlineData("jumlah pesanan per status")]
    [InlineData("pesanan per bulan")]
    [InlineData("pesanan tiap minggu")]
    [InlineData("bulan apa pesanan paling banyak?")]
    [InlineData("kapan M-03 terakhir diservis dan kapan berikutnya?")]
    [InlineData("detail WO-2026-0136")]
    [InlineData("5 pesanan terbaru")]
    [InlineData("berapa hari pengirimannya?")]
    public void Grouping_and_codes_are_not_a_time(string question)
    {
        var found = Find(question);

        Assert.False(found.NamesTime);
        Assert.Empty(found.Periods);
    }

    /// <summary>Reading these as the whole month would answer a wider question than the one asked.</summary>
    [Theory]
    [InlineData("pesanan sejak Oktober")]
    [InlineData("pesanan sebelum bulan ini")]
    [InlineData("pesanan minggu pertama Desember 2026")]
    [InlineData("pesanan akhir bulan ini")]
    [InlineData("pesanan 3 bulan terakhir")]
    [InlineData("pesanan 7 hari terakhir")]
    [InlineData("pesanan kuartal 3 2026")]
    [InlineData("pesanan dari Oktober sampai akhir Desember")]
    [InlineData("pesanan akhir Oktober sampai Desember")]
    [InlineData("pesanan tanggal 31 November 2026")]
    public void What_the_code_cannot_work_out_names_a_time_without_a_period(string question)
    {
        var found = Find(question);

        Assert.True(found.NamesTime);
        Assert.Empty(found.Periods);
    }

    [Fact]
    public void Two_periods_are_both_found() =>
        Assert.Equal(
            [(Day("2026-10-01"), Day("2026-10-31")), (Day("2026-11-01"), Day("2026-11-30"))],
            Find("bandingkan pesanan Oktober dan November").Periods.Order());

    [Theory]
    [InlineData(true, "2026-11-01")]
    [InlineData(false, "2027-11-01")]
    public void A_month_without_a_year_is_the_last_one_or_the_next_one(bool past, string first) =>
        Assert.Equal(Day(first), PeriodMentions.Find("bulan November", Today, past).Periods[0].First);

    private static PeriodMentions Find(string question) => PeriodMentions.Find(question, Today, past: true);

    private static DateOnly Day(string text) => DateOnly.ParseExact(text, "yyyy-MM-dd", CultureInfo.InvariantCulture);
}
