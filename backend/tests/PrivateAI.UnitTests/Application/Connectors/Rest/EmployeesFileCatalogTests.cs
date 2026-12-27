using System.Text.Json;
using PrivateAI.Sources.Attendance;
using PrivateAI.Sources.Employees;
using PrivateAI.Sources.Querying;
using Staff = PrivateAI.UnitTests.Application.Attendance.Employees;

namespace PrivateAI.UnitTests.Application.Connectors.Rest;

/// <summary>
/// The fields of the employees' connector file answer as the fields in code: the same text for the model and the same
/// chart, for every argument with every way of writing a value. The cases that were chosen by hand are in
/// <see cref="Employees.EmployeeToolboxTests"/>, which compares each of them too.
/// </summary>
public sealed class EmployeesFileCatalogTests
{
    private const int Combinations = 3_000;

    private static readonly DateOnly Today = new(2026, 12, 20);

    /// <summary>The dummy's employees, and some with details that are missing, still to come or on 29 February.</summary>
    private static readonly Employee[] Everyone =
    [
        .. Staff.All,
        new("K-010", "Budi Hartono", "Gudang", null, null, null, null, null, null),
        new("K-007", "Tono Kota", "Produksi", "SMA Negeri 2 Garut", new DateOnly(2027, 1, 4), "Jl. Kota Baru No. 7", new DateOnly(2000, 2, 29), "Garut", "SMA"),
        new("X-100", "Maya Lestari", "Human Resources", "Kursus menjahit", new DateOnly(2024, 2, 29), "Jl. Produksi 5", new DateOnly(1988, 12, 20), "Kota Baru", "Kursus"),
        new("k-011", "Gina Pratama", "gudang", " ", new DateOnly(2026, 12, 20), "Jl. Mawar", new DateOnly(1960, 1, 1), " bekasi ", "s1"),
    ];

    private static readonly string[] Fields =
    [
        "karyawan", "dept", "kota", "pendidikan", "lulusan", "alamat", "umur", "masa_kerja", "tahun_lahir", "tahun_masuk",
        "tanggal_lahir", "tanggal_masuk", "ulang_tahun", "ulang_tahun_kerja", "nik", "Bagian", "usia", "masa kerjanya", "status",
    ];

    private static readonly string[] Values =
    [
        "Budi", "budi, siti", "K-002", "k002", "002", "2", "nik,nama", "saya mau data employeenya", "semua karyawan", "pegawai", "Employees", "-", "semua",
        "Gudang", "bukan Produksi", "QC", "prod", "Keuangan", "kosong", "bukan kosong", "Bekasi, Cikarang", "Kota Bekasi", "bukan kota karawang", "Kota Baru",
        "S1", "s-1 atau D3", "SMA", "Kursus", "ITB", "teknik", "absensi", "data absensinya", "Jl.", "Griya Asri", ">30", "di atas 50", "30-40", "kurang dari 5",
        "90-an", "2018", "sebelum 2018", "2020-2022", "Desember 2026", "bulan ini", "bulan depan", "hari ini", "minggu depan", "genap 5 tahun", "ke-10 tahun depan",
        "2015-01-01 sampai 2020-12-31", "umur", "departemen", "per kota", "masa kerja", "tidak tercatat", ".",
    ];

    private static readonly string[] Orders =
    [
        "umur tertua", "termuda", "masa kerja terlama", "terbaru", "terakhir masuk", "nama", "nama z-a", "tanggal masuk terbaru", "tahun lahir", "ulang tahun terdekat",
        "umur karyawan tertua", "pendidikan tertinggi", "kota", "gaji", "masa kerja >2", "terlama",
        "paling tua", "paling muda", "oldest", "youngest", "paling lama", "paling baru", "senior", "junior", "longest", "newest", "terakhir",
    ];

    private static readonly string[] Groups =
        ["dept", "kota", "pendidikan", "umur", "masa kerja", "tahun lahir", "tahun_masuk", "dept, pendidikan", "umur dan kota", "karyawan", "lulusan", "bagian per usia"];

    private static readonly string[] Measures =
        ["jumlah", "jumlah karyawan", "rata-rata umur", "rata-rata masa kerja", "rata-rata", "tertua", "termuda", "terlama", "terbaru", "persen", "tahun masuk terbaru", "gaji"];

    [Fact]
    public void Every_value_of_every_field_is_read_alike()
    {
        foreach (var field in Fields)
        {
            foreach (var value in Values)
            {
                AssertSame((field, value));
            }
        }
    }

    [Fact]
    public void Every_order_group_and_measure_is_read_alike()
    {
        foreach (var order in Orders)
        {
            AssertSame(("urut", order));
            AssertSame(("urut", order), ("teratas", "3"));
        }

        foreach (var group in Groups)
        {
            foreach (var measure in Measures)
            {
                AssertSame(("per", group), ("hitung", measure));
                AssertSame(("per", group), ("hitung", measure), ("jenis", "bar"));
                AssertSame(("per", group), ("hitung", measure), ("jenis", "pie"), ("urut", "terbanyak"));
            }
        }
    }

    [Fact]
    public void Arguments_together_are_read_alike()
    {
        // The same questions every time: a failure can be repeated.
        var random = new Random(20261220);
        for (var question = 0; question < Combinations; question++)
        {
            var arguments = new Dictionary<string, string>();
            for (var field = random.Next(3); field >= 0; field--)
            {
                arguments[Pick(Fields)] = Pick(Values);
            }

            Sometimes("urut", Orders);
            Sometimes("teratas", ["1", "tiga", "semua"]);
            Sometimes("per", Groups);
            Sometimes("hitung", Measures);
            Sometimes("jenis", ["pie", "bar", "grafik", "tabel"]);
            AssertSame([.. arguments.Select(argument => (argument.Key, argument.Value))]);

            void Sometimes(string name, string[] choices)
            {
                if (random.Next(3) == 0)
                {
                    arguments[name] = Pick(choices);
                }
            }

            string Pick(string[] choices) => choices[random.Next(choices.Length)];
        }
    }

    private static void AssertSame(params (string Name, string Value)[] asked)
    {
        var arguments = asked.ToDictionary(argument => argument.Name, argument => argument.Value);
        // Few enough that lists are cut short too.
        var limits = new AttendanceOptions { MaxEmployeesForModel = 6 };

        var before = EmployeesFile.Answer(EmployeeFields.Instance, arguments, Everyone, Today, limits);
        var now = EmployeesFile.Answer(arguments, Everyone, Today, limits);

        if (before.Text != now.Text || JsonSerializer.Serialize(before.Chart) != JsonSerializer.Serialize(now.Chart))
        {
            Assert.Fail($"{string.Join(", ", asked)}\nin code:\n{before.Text}\nfrom the file:\n{now.Text}");
        }
    }
}
