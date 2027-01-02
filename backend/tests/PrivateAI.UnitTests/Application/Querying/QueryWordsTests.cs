using PrivateAI.Sources.Querying;

namespace PrivateAI.UnitTests.Application.Querying;

/// <summary>
/// Numbers and periods as users write them, read by the code so the model never has to work out "more than 50",
/// "minggu depan" or "90-an" itself.
/// </summary>
public sealed class QueryWordsTests
{
    // Sunday 20 December 2026.
    private static readonly DateOnly Today = new(2026, 12, 20);

    [Theory]
    [InlineData(">50", 51, null)]
    [InlineData("di atas 50", 51, null)]
    [InlineData("diatas 50 tahun", 51, null)]
    [InlineData("more than 50", 51, null)]
    [InlineData(">=40", 40, null)]
    [InlineData("40 tahun ke atas", 40, null)]
    [InlineData("minimal 40", 40, null)]
    [InlineData("lebih dari atau sama dengan 40", 40, null)]
    [InlineData("<30", null, 29)]
    [InlineData("di bawah 30", null, 29)]
    [InlineData("belum 2 tahun", null, 1)]
    [InlineData("<=30", null, 30)]
    [InlineData("tidak lebih dari 30", null, 30)]
    [InlineData("30-40", 30, 40)]
    [InlineData("antara 40 dan 30", 30, 40)]
    [InlineData("35", 35, 35)]
    [InlineData("sebelum 2018", null, 2017)]
    [InlineData("sejak 2020", 2020, null)]
    [InlineData("90-an", 1990, 1999)]
    [InlineData("tahun 80an", 1980, 1989)]
    [InlineData("2000an", 2000, 2009)]
    public void A_number_range_is_read_as_the_user_wrote_it(string text, int? min, int? max) =>
        Assert.Equal(new NumberRange(min, max), NumberRange.Parse(text));

    [Theory]
    [InlineData("tua")]
    [InlineData("2,5")]
    [InlineData("20 30 40")]
    public void Text_without_one_or_two_whole_numbers_is_no_range(string text) => Assert.Null(NumberRange.Parse(text));

    [Theory]
    [InlineData("hari ini", "2026-12-20", "2026-12-20")]
    [InlineData("besok", "2026-12-21", "2026-12-21")]
    [InlineData("kemarin", "2026-12-19", "2026-12-19")]
    [InlineData("minggu ini", "2026-12-14", "2026-12-20")]
    [InlineData("minggu depan", "2026-12-21", "2026-12-27")]
    [InlineData("minggu lalu", "2026-12-07", "2026-12-13")]
    [InlineData("bulan ini", "2026-12-01", "2026-12-31")]
    [InlineData("Bulan Depan", "2027-01-01", "2027-01-31")]
    [InlineData("bulan lalu", "2026-11-01", "2026-11-30")]
    [InlineData("tahun depan", "2027-01-01", "2027-12-31")]
    [InlineData("Januari", "2027-01-01", "2027-01-31")]
    [InlineData("desember", "2026-12-01", "2026-12-31")]
    [InlineData("bulan Maret 2021", "2021-03-01", "2021-03-31")]
    [InlineData("2020", "2020-01-01", "2020-12-31")]
    [InlineData("2026-12-18", "2026-12-18", "2026-12-18")]
    [InlineData("2026-12-31 sampai 2026-12-01", "2026-12-01", "2026-12-31")]
    [InlineData("12 jan 2026", "2026-01-12", "2026-01-12")]
    [InlineData("tanggal 7 Desember", "2026-12-07", "2026-12-07")]
    [InlineData("1 sampai 5 Desember 2026", "2026-12-01", "2026-12-05")]
    [InlineData("tanggal 1 sampai dengan 5 Desember 2026", "2026-12-01", "2026-12-05")]
    [InlineData("1-5 Desember", "2026-12-01", "2026-12-05")]
    [InlineData("Oktober sampai Desember 2026", "2026-10-01", "2026-12-31")]
    [InlineData("dari bulan Oktober hingga bulan Desember", "2026-10-01", "2026-12-31")]
    [InlineData("November 2026 - Januari 2027", "2026-11-01", "2027-01-31")]
    [InlineData("November sampai Januari 2027", "2026-11-01", "2027-01-31")] // the November before it
    [InlineData("28 November sampai 5 Desember 2026", "2026-11-28", "2026-12-05")]
    [InlineData("1 Desember sampai hari ini", "2026-12-01", "2026-12-20")]
    [InlineData("minggu lalu sampai hari ini", "2026-12-07", "2026-12-20")]
    [InlineData("2025 sampai 2026", "2025-01-01", "2026-12-31")]
    public void A_period_is_worked_out_from_today(string text, string first, string last) =>
        Assert.Equal((DateOnly.Parse(first, System.Globalization.CultureInfo.InvariantCulture), DateOnly.Parse(last, System.Globalization.CultureInfo.InvariantCulture)), PeriodReader.Read(text, Today));

    [Theory]
    [InlineData("kapan-kapan")]
    [InlineData("2026-13-45")]
    [InlineData("31 November 2026")]
    [InlineData("5 sampai 1 Desember 2026")]
    [InlineData("Desember 2026 sampai Oktober 2026")]
    [InlineData("Oktober sampai selesai")]
    [InlineData("0000")]
    [InlineData("Desember 0000")]
    public void Words_that_name_no_period_are_no_period(string text) => Assert.Null(PeriodReader.Read(text, Today));

    [Theory]
    [InlineData("Quality Control", "qc", true)]
    [InlineData("S1 Kimia, Institut Teknologi Bandung", "ITB", true)]
    [InlineData("S1 Kimia, Institut Teknologi Bandung", "teknologi", true)]
    [InlineData("Perum Griya Asri Blok C2 No. 5, Bekasi", "perum griya asri", true)]
    [InlineData("Jl. Kenanga No. 14, Bekasi", "ITB", false)]
    public void Free_text_holds_a_part_or_its_initials(string text, string part, bool holds) => Assert.Equal(holds, QueryText.Holds(text, part));
}
