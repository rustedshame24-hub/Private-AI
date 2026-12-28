namespace PrivateAI.UnitTests.Application.Attendance;

/// <summary>
/// The arguments of attendance questions, in every combination: what the scenarios A–G ask, what models were measured to send,
/// and values that cannot be read.
/// </summary>
internal static class AttendanceQuestions
{
    private static readonly (string Name, string Value)[] Nothing = [];

    private static readonly (string Name, string Value)[][] Filters =
    [
        Nothing,
        [("karyawan", "K-001")], [("karyawan", "budi")], [("karyawan", "Budi, Siti")], [("karyawan", "nik,nama")], [("karyawan", "bukan Rina")], [("karyawan", "Gudang")],
        [("karyawan", "semua karyawan")], [("nik", "k002")], [("karyawan", "K-777")],
        [("dept", "gudang")], [("dept", "bukan gudang")], [("dept", "QC")], [("dept", "yang tidak hadir")], [("dept", "departemen")], [("dept", "Keuangan")],
        [("status", "hadir")], [("status", "sakit")], [("status", "tidak hadir")], [("status", "yang sakit")], [("status", "hari sakit")], [("status", "status cuti")],
        [("status", "kehadiran")], [("status", "semua status")], [("status", "hadir, sakit, cuti")], [("status", "hadir,sakit,cuti, tidak hadir")],
        [("status", "berdasarkan status")], [("status", "terlambat")], [("status", "hilang")], [("status", "bukan hadir")], [("status", "kosong")], [("status", "absen")],
        [("terlambat", "ya")], [("terlambat", "tidak")], [("terlambat", "tidak terlambat")], [("terlambat", "mungkin")], [("tanpa_absen_pulang", "ya")],
        [("jam_masuk", ">08:10")], [("jam_masuk", "<7:50")], [("jam_masuk", "07:45-08:00")], [("jam_masuk", "pagi")], [("jam_pulang", "kosong")],
        [("menit_terlambat", ">10")], [("hari", "Jumat")], [("hari", "Minggu")], [("hari", "Senin, Rabu")], [("minggu", "2026-12-14 s/d 2026-12-20")], [("bulan", "2026-12")],
        [("tanggal", "2026-12-02")], [("tanggal", "minggu lalu")], [("tanggal", "kapan saja")],
        [("pendidikan", "S1")], [("pendidikan", "s-1, SMK")], [("kota", "Kota Bekasi")], [("kota", "Gudang")], [("kota", "bukan Bekasi")], [("lulusan", "ITB")],
        [("umur", ">30")], [("umur", "30-an")], [("masa_kerja", "<5")], [("umur", "tua")],
        [("dept", "Produksi"), ("status", "sakit")], [("karyawan", "Budi"), ("terlambat", "ya")], [("kota", "Bekasi"), ("dept", "Gudang")], [("warna", "biru")],
    ];

    private static readonly (string Name, string Value)[][] Groups =
    [
        Nothing,
        [("per", "karyawan")], [("per", "dept")], [("per", "status")], [("per", "tanggal")], [("per", "hari")], [("per", "minggu")], [("per", "bulan")],
        [("per", "pendidikan")], [("per", "kota")], [("per", "umur")], [("per", "masa kerja")], [("per", "dept, status")], [("per", "karyawan dan status")], [("per", "jam masuk")],
    ];

    private static readonly (string Name, string Value)[][] Measures =
    [
        Nothing,
        [("hitung", "jumlah")], [("hitung", "jumlah terlambat")], [("hitung", "jumlah tidak hadir")], [("hitung", "persen hadir")], [("hitung", "persen kehadiran")],
        [("hitung", "jumlah tanpa absen pulang")], [("hitung", "jumlah karyawan")], [("hitung", "rata-rata jam masuk")], [("hitung", "menit terlambat tertinggi")],
        [("hitung", "rata-rata umur")], [("hitung", "gaji")],
    ];

    private static readonly (string Name, string Value)[][] Charts = [Nothing, [("jenis", "pie")], [("jenis", "bar")]];

    private static readonly (string Name, string Value)[][] Orders =
        [[("urut", "terbanyak"), ("teratas", "2")], [("urut", "tersedikit"), ("teratas", "1")], [("urut", "tanggal terbaru"), ("teratas", "3")], [("urut", "jam masuk"), ("teratas", "banyak")]];

    /// <summary>Every filter with every group, measure and chart, and the orders with every group, measure and a few filters.</summary>
    public static IEnumerable<IReadOnlyDictionary<string, string>> All =>
        Combined(Filters, Groups, Measures, Charts).Concat(Combined([Filters[0], Filters[1], Filters[18], Filters[32]], Groups, Measures, Charts, Orders));

    /// <summary>Fewer of them: every filter, group and measure alone and with a chart.</summary>
    public static IEnumerable<IReadOnlyDictionary<string, string>> Some =>
        Combined(Filters, Charts).Concat(Combined(Groups, Measures, Charts)).Concat(Combined(Filters, [Groups[2], Groups[4]])).Concat(Combined(Groups, Orders));

    private static IEnumerable<IReadOnlyDictionary<string, string>> Combined(params (string Name, string Value)[][][] parts) =>
        parts.Aggregate(
                (IEnumerable<IEnumerable<(string Name, string Value)>>)[Nothing],
                (combined, part) => combined.SelectMany(before => part.Select(next => before.Concat(next))))
            .Select(arguments => arguments.ToDictionary(argument => argument.Name, argument => argument.Value));
}
