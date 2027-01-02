using PrivateAI.SharedKernel.Tools;
using PrivateAI.Sources.Connectors;
using PrivateAI.UnitTests.Architecture;

namespace PrivateAI.UnitTests.Application.Connectors;

/// <summary>The sentences the demo customer's own connector files give, as they were before the page stopped knowing these systems.</summary>
public sealed class DemoLookupsTests
{
    private static readonly DateOnly Today = new(2026, 12, 20);

    [Theory]
    [InlineData("attendance", "data_absensi", 42, "Absensi harian departemen Produksi, 1–18 Des 2026: 42 catatan", "dept=Produksi", "dari=2026-12-01", "sampai=2026-12-18")]
    [InlineData("attendance", "data_absensi", 1, "Absensi harian K-001, 2 Des 2026: 1 catatan", "karyawan=K-001", "dari=2026-12-02", "sampai=2026-12-02")]
    [InlineData("attendance", "data_absensi", 24, "Absensi harian semua karyawan, 30 Nov – 4 Des 2026: 24 catatan", "karyawan=None", "dept=semua", "dari=2026-11-30", "sampai=2026-12-04")]
    [InlineData("attendance", "data_absensi", 2, "Absensi harian terlambat, 14–20 Des 2026: 2 catatan", "terlambat=ya", "dari=2026-12-14", "sampai=2026-12-20")]
    [InlineData("attendance", "jumlah_absensi", 84, "Jumlah hari per status, 1–31 Des 2026: 84 hari", "per=status", "jenis=pie", "dari=2026-12-01", "sampai=2026-12-31")]
    [InlineData("attendance", "jumlah_absensi", 84, "Persen hadir per departemen, 1–31 Des 2026: dari 84 hari", "per=dept", "hitung=persen hadir", "dari=2026-12-01", "sampai=2026-12-31")]
    [InlineData("employees", "data_karyawan", 6, "Data semua karyawan: 6 karyawan")]
    [InlineData("employees", "data_karyawan", 2, "Data karyawan kota Bekasi, pendidikan S1: 2 karyawan", "kota=Bekasi", "pendidikan=S1")]
    [InlineData("employees", "data_karyawan", 1, "Data semua karyawan, urut masa kerja terlama, 1 teratas: 1 karyawan", "urut=masa kerja terlama", "teratas=1")]
    [InlineData("employees", "data_karyawan", 3, "Data karyawan ulang tahun bulan ini: 3 karyawan", "ulang_tahun=bulan ini")]
    [InlineData("employees", "jumlah_karyawan", 6, "Rata-rata umur per departemen: dari 6 karyawan", "per=dept", "hitung=rata-rata umur")]
    [InlineData("maintenance", "downtime_summary", 8, "Downtime per mesin, 1–31 Des 2026: 8 baris", "group_by=asset", "from=2026-12-01", "to=2026-12-31", "chart=bar")]
    [InlineData("maintenance", "work_order_summary", 1, "Jumlah work order per status, status work order terbuka: 1 baris", "group_by=status", "status=open")]
    [InlineData("maintenance", "list_work_orders", 4, "Daftar work order, mesin M-08, prioritas tinggi: 4 work order", "asset=M-08", "priority=high")]
    [InlineData("maintenance", "list_assets", 2, "Daftar mesin, Lini A, status mesin rusak: 2 mesin", "line=Lini A", "status=down")]
    [InlineData("maintenance", "list_maintenance_schedule", 3, "Jadwal perawatan, perawatan yang terlambat: 3 jadwal", "overdue=true")]
    [InlineData("maintenance", "get_work_order", 1, "Detail work order, number WO-2026-0136: 1 work order", "number=WO-2026-0136")]
    public void A_lookup_reads_as_a_sentence(string connector, string tool, int records, string sentence, params string[] arguments)
    {
        var given = arguments.Select(argument => argument.Split('=')).ToDictionary(argument => argument[0], argument => argument[1]);

        Assert.Equal(sentence, Of(connector).Describe(new Lookup(tool, given, Succeeded: true, records, Today))!.Text);
    }

    [Theory]
    [InlineData("attendance", "bantuan_absensi")]
    [InlineData("employees", "bantuan_karyawan")]
    public void The_help_tools_look_nothing_up(string connector, string tool) =>
        Assert.Null(Of(connector).Describe(new Lookup(tool, new Dictionary<string, string>(), Succeeded: true, 0, Today)));

    [Theory]
    [InlineData("attendance", "data_absensi", true)]
    [InlineData("attendance", "jumlah_absensi", false)]
    [InlineData("attendance", "bantuan_absensi", false)]
    [InlineData("employees", "data_karyawan", true)]
    [InlineData("maintenance", "list_work_orders", true)]
    [InlineData("maintenance", "work_order_summary", false)]
    [InlineData("maintenance", "delete_work_order", false)] // a tool the source does not have
    public void A_tool_lists_records_or_counts_them(string connector, string tool, bool lists) => Assert.Equal(lists, Of(connector).ListsRecords(tool));

    [Theory]
    [InlineData("attendance", "Hadir", 1)]
    [InlineData("attendance", "Sakit", 2)]
    [InlineData("attendance", "Cuti", 3)]
    [InlineData("employees", "S1", null)]
    [InlineData("maintenance", "waiting_parts", 3)]
    public void A_status_has_the_color_it_had(string connector, string value, int? place) => Assert.Equal(place, Of(connector).PlaceOf(value));

    private static ILookupView Of(string connector) => ConnectorLookups.Of(ConnectorFileReader.Read(
        $"{connector}.json",
        File.ReadAllText(Path.Combine(Repository.DemoCustomer, "connectors", $"{connector}.json")),
        path => File.ReadAllText(Path.Combine(Repository.DemoCustomer, path))));
}
