using System.Globalization;

namespace PrivateAI.QualityTests.Knowledge;

/// <summary>What a search question is about; each kind is counted on its own.</summary>
internal enum SearchKind
{
    /// <summary>Names a machine, work order or part as the documents write it.</summary>
    Code,

    /// <summary>Worded differently from the document.</summary>
    Meaning,

    /// <summary>Turns on a rare word that is not a code, such as LOTO or POM.</summary>
    RareWord,

    /// <summary>Names a code no document has: nothing may be found.</summary>
    MissingCode,

    /// <summary>Names a code in another way than the documents: "wo 0134", "m05".</summary>
    CodeWrittenDifferently,

    /// <summary>The second message of a conversation.</summary>
    Conversation,

    /// <summary>About a document that has a newer version: only the new one may be found.</summary>
    Version,

    /// <summary>With a name that says nothing about its topic, in documents made from one template. Not part of the seventy.</summary>
    Name,

    /// <summary>Nothing the documents are about, asked with words they do use ("berapa jam"): nothing may be found.</summary>
    OffTopic,
}

/// <summary>One made-up document about one topic.</summary>
/// <param name="FileName">The file it is uploaded as when every topic has its own file.</param>
/// <param name="Text">Its text; what comes before the first colon names the topic.</param>
internal sealed record SearchTopic(string FileName, string Text)
{
    /// <summary>How the text begins; a passage without it does not say what its facts are about.</summary>
    public string Name => Text[..Text.IndexOf(':', StringComparison.Ordinal)];
}

/// <summary>A question, and the topic and fact that answer it.</summary>
/// <param name="Topic">File name of the topic; <c>null</c> when nothing may be found.</param>
/// <param name="Fact">Words of the topic that answer the question.</param>
/// <param name="Earlier">The message before it, for a conversation.</param>
internal sealed record SearchQuestion(SearchKind Kind, string Text, string? Topic = null, string? Fact = null, string? Earlier = null);

/// <summary>
/// The seventy questions of the document search, approved by the project owner on 2026-12-29 (docs/arsitektur/03-hasil-ukur.md,
/// "Rancangan R3", section 9), and the made-up factory documents they are about. The ten handbook passages and their
/// questions come from <see cref="IndonesianRetrievalQualityTests"/>.
/// </summary>
internal static class DocumentSearchDataset
{
    private const string LeaveQuestion = "berapa hari cuti tahunan untuk karyawan tetap?";
    private const string OvertimeQuestion = "lembur jam pertama dibayar berapa ?";
    private const string WorkOrderQuestion = "apa penyebab WO-2026-0134 ?";

    /// <summary>What the older version of the shift handover says; <see cref="ShiftHandover"/> replaces it.</summary>
    public static readonly SearchTopic OldShiftHandover = new(
        "serah-terima-shift-lama.md",
        "Serah terima shift: mulai 15 menit sebelum pergantian shift. Yang dicatat: jumlah produksi saja. Buku serah terima ditandatangani leader shift lama.");

    public static readonly SearchTopic ShiftHandover = new(
        "serah-terima-shift.md",
        "Serah terima shift: mulai 10 menit sebelum pergantian shift. Yang dicatat: jumlah produksi, jumlah reject, dan mesin yang bermasalah. Buku serah terima ditandatangani leader shift lama dan leader shift baru.");

    /// <summary>One spec sheet per machine: the same template, so only the code tells them apart.</summary>
    private static readonly (string Machine, int Tons, int Line, string Pressure, int Nozzle, int Cycle, string Oil)[] Machines =
    [
        ("M-01", 150, 1, "1.200", 210, 22, "ISO VG 32"),
        ("M-02", 180, 1, "1.350", 220, 25, "ISO VG 46"),
        ("M-03", 220, 1, "1.400", 215, 30, "ISO VG 46"),
        ("M-04", 250, 2, "1.500", 225, 27, "ISO VG 68"),
        ("M-05", 350, 2, "1.450", 230, 28, "ISO VG 46"),
        ("M-06", 280, 2, "1.380", 235, 33, "ISO VG 32"),
        ("M-07", 120, 3, "1.100", 205, 19, "ISO VG 68"),
        ("M-08", 450, 3, "1.600", 240, 36, "ISO VG 46"),
    ];

    /// <summary>One report per work order, the same template; the part number appears in one report only.</summary>
    private static readonly (string WorkOrder, string Machine, string Cause, string Part, int Hours, string Shift)[] WorkOrders =
    [
        ("WO-2026-0129", "M-01", "heater barrel zona 2 putus", "HT-2210", 4, "A"),
        ("WO-2026-0130", "M-04", "sensor suhu mold memberi nilai salah", "TS-1180", 2, "B"),
        ("WO-2026-0131", "M-02", "seal silinder clamp bocor sehingga oli hidrolik menetes", "HX-4410", 3, "C"),
        ("WO-2026-0132", "M-06", "screw tersumbat material yang terbakar", "SC-7702", 6, "A"),
        ("WO-2026-0133", "M-08", "pompa hidrolik berisik dan tekanan turun", "HP-3305", 8, "B"),
        ("WO-2026-0134", "M-05", "nozzle retak karena benturan saat ganti mold", "NZ-5520", 5, "C"),
        ("WO-2026-0135", "M-03", "limit switch pintu pengaman tidak terbaca", "LS-0907", 1, "A"),
        ("WO-2026-0136", "M-07", "selang air pendingin mold bocor", "WH-6613", 2, "B"),
    ];

    /// <summary>One sheet per plastic, the same template; its short name has no digits, so it does not look like a code.</summary>
    private static readonly (string Material, int Drying, int Hours, int Barrel)[] Materials =
        [("ABS", 80, 3, 230), ("PC", 120, 4, 290), ("POM", 85, 2, 200), ("PBT", 125, 5, 250)];

    /// <summary>One sheet per supplier, the same template: only names tell them apart. For <see cref="NameQuestions"/>.</summary>
    private static readonly (string Name, string Goods, int Days, int Payment, string Contact)[] Suppliers =
    [
        ("Sinar Jaya", "resin ABS", 7, 30, "Ratna"),
        ("Sinar Abadi", "resin PC", 14, 45, "Dewi"),
        ("Maju Bersama", "oli hidrolik", 3, 30, "Hendra"),
        ("Karya Mandiri", "heater barrel", 10, 60, "Yusuf"),
        ("Mandiri Jaya", "seal silinder", 5, 30, "Lestari"),
        ("Tunas Baru", "kardus kemasan", 2, 14, "Wahyu"),
        ("Baru Makmur", "palet kayu", 4, 14, "Fitri"),
        ("Anugerah Abadi", "sensor suhu", 21, 45, "Bagus"),
    ];

    /// <summary>The words that answer each of <see cref="IndonesianRetrievalQualityTests.Answerable"/>, in its order.</summary>
    private static readonly string[] MeaningFacts =
    [
        "60 derajat", "kunci torsi 120 Nm", "4.000 jam", "tim maintenance", "12 hari", "enam hari", "1,5 kali", "18 jam per minggu",
        "sepatu safety", "petugas P3K", "Reset Password", "90 hari", "14 hari", "Rp150.000", "kotak merah", "3 persen",
        "gudang kering", "FIFO", "jalur evakuasi", "parkir timur",
    ];

    /// <summary>Every document that is in force: one topic each, <see cref="OldShiftHandover"/> left out.</summary>
    public static IReadOnlyList<SearchTopic> Topics { get; } =
    [
        .. IndonesianRetrievalQualityTests.Passages.Select((text, index) => new SearchTopic(RagAnswerQualityTests.FileNames[index], text)),
        .. Machines.Select(machine => new SearchTopic(SpecFile(machine.Machine), string.Create(CultureInfo.InvariantCulture,
            $"Spesifikasi mesin {machine.Machine}: mesin injeksi plastik {machine.Tons} ton di Line {machine.Line}. Tekanan injeksi maksimal {machine.Pressure} bar, suhu nozzle {machine.Nozzle} derajat Celsius, dan waktu siklus standar {machine.Cycle} detik. Oli hidrolik memakai {machine.Oil}; ganti setiap 4.000 jam operasi."))),
        .. WorkOrders.Select(order => new SearchTopic(ReportFile(order.WorkOrder), string.Create(CultureInfo.InvariantCulture,
            $"Laporan perbaikan {order.WorkOrder}: mesin {order.Machine} berhenti karena {order.Cause}. Teknisi shift {order.Shift} mengganti part {order.Part}, lalu mesin diuji dan kembali berproduksi setelah {order.Hours} jam."))),
        .. Materials.Select(material => new SearchTopic(MaterialFile(material.Material), string.Create(CultureInfo.InvariantCulture,
            $"Lembar material {material.Material}: keringkan resin {material.Material} pada suhu {material.Drying} derajat Celsius selama {material.Hours} jam sebelum dipakai. Suhu barrel {material.Barrel} derajat Celsius. Sisa resin disimpan di wadah tertutup."))),
        new("sop-loto.md", "SOP LOTO (Lockout Tagout): sebelum memperbaiki mesin, matikan breaker utama, lalu pasang gembok merah dan kartu tanda milik teknisi. Buang sisa tekanan hidrolik dan angin. Hanya teknisi yang memasang gembok yang boleh melepasnya."),
        new("panduan-andon.md", "Panduan lampu andon: hijau berarti line berjalan normal, kuning berarti operator meminta bantuan leader, dan merah berarti line berhenti. Leader datang paling lambat tiga menit setelah lampu kuning menyala."),
        new("checksheet-tpm.md", "Checksheet TPM (Total Productive Maintenance): operator mengisi checksheet setiap awal shift, yaitu kebersihan mesin, level oli, dan suara yang tidak biasa. Leader memeriksa dan menandatanganinya di akhir shift."),
        new("kebijakan-cuti-kontrak.md", "Kebijakan cuti karyawan kontrak: karyawan kontrak berhak atas 6 hari cuti setelah bekerja enam bulan. Cuti yang tidak diambil hangus saat kontrak berakhir."),
        new("perjanjian-kerja-kontrak.md", "Perjanjian kerja karyawan kontrak: masa kontrak paling lama satu tahun dan bisa diperpanjang satu kali. Perpanjangan dibicarakan paling lambat 30 hari sebelum kontrak berakhir."),
        ShiftHandover,
    ];

    /// <summary>Uploaded next to <see cref="Topics"/> for <see cref="NameQuestions"/> only, so the seventy keep the documents they were approved with.</summary>
    public static IReadOnlyList<SearchTopic> SupplierTopics { get; } =
    [
        .. Suppliers.Select(supplier => new SearchTopic(SupplierFile(supplier.Name), string.Create(CultureInfo.InvariantCulture,
            $"Data pemasok {supplier.Name}: memasok {supplier.Goods}, waktu kirim {supplier.Days} hari kerja, pembayaran {supplier.Payment} hari setelah faktur diterima. Kontak bagian penjualan: {supplier.Contact}."))),
    ];

    /// <summary>What the search on words is for; added in R3b, when the seventy were nearly all right without it.</summary>
    public static IReadOnlyList<SearchQuestion> NameQuestions { get; } =
    [
        new(SearchKind.Name, "waktu kirim Sinar Abadi berapa hari ?", SupplierFile("Sinar Abadi")),
        new(SearchKind.Name, "kontak penjualan Tunas Baru siapa ?", SupplierFile("Tunas Baru")),
        new(SearchKind.Name, "Mandiri Jaya memasok apa ?", SupplierFile("Mandiri Jaya")),
        new(SearchKind.Name, "pembayaran ke Karya Mandiri berapa hari ?", SupplierFile("Karya Mandiri")),
        new(SearchKind.Name, "Ratna dari pemasok mana ?", SupplierFile("Sinar Jaya")),
        new(SearchKind.Name, "Wahyu kerja di pemasok apa ?", SupplierFile("Tunas Baru")),
        new(SearchKind.Name, "nomor pemasoknya Bagus yang mana ?", SupplierFile("Anugerah Abadi")),
        new(SearchKind.Name, "Baru Makmur kirimnya berapa lama ?", SupplierFile("Baru Makmur")),
        new(SearchKind.Name, "maju bersama brp hari kirimnya ?", SupplierFile("Maju Bersama")),
        new(SearchKind.Name, "jatuh tempo faktur Sinar Jaya ?", SupplierFile("Sinar Jaya")),
        new(SearchKind.Name, "Lestari itu kontak pemasok mana ?", SupplierFile("Mandiri Jaya")),
        new(SearchKind.Name, "siapa pemasok kardus ?", SupplierFile("Tunas Baru")),
    ];

    public static IReadOnlyList<SearchQuestion> Questions { get; } =
    [
        new(SearchKind.Code, "Berapa tekanan injeksi maksimal mesin M-05?", SpecFile("M-05"), "1.450 bar"),
        new(SearchKind.Code, "Waktu siklus standar M-02 berapa detik?", SpecFile("M-02"), "25 detik"),
        new(SearchKind.Code, "Mesin M-07 kapasitasnya berapa ton?", SpecFile("M-07"), "120 ton"),
        new(SearchKind.Code, "Suhu nozzle M-03 berapa?", SpecFile("M-03"), "215 derajat"),
        new(SearchKind.Code, "M-08 pakai oli hidrolik apa?", SpecFile("M-08"), "ISO VG 46"),
        new(SearchKind.Code, "Apa penyebab WO-2026-0134?", ReportFile("WO-2026-0134"), "nozzle retak"),
        new(SearchKind.Code, "WO-2026-0131 ditangani berapa jam?", ReportFile("WO-2026-0131"), "3 jam"),
        new(SearchKind.Code, "Shift mana yang menangani WO-2026-0136?", ReportFile("WO-2026-0136"), "shift B"),
        new(SearchKind.Code, "Part HX-4410 dipakai untuk perbaikan apa?", ReportFile("WO-2026-0131"), "seal silinder"),
        new(SearchKind.Code, "Kerusakan apa yang perbaikannya memakai part NZ-5520?", ReportFile("WO-2026-0134"), "nozzle retak"),
        .. IndonesianRetrievalQualityTests.Answerable.Select((item, index) =>
            new SearchQuestion(SearchKind.Meaning, item.Question, RagAnswerQualityTests.FileNames[item.Passage], MeaningFacts[index])),
        .. IndonesianRetrievalQualityTests.Unanswerable.Select(question => new SearchQuestion(SearchKind.OffTopic, question)),

        new(SearchKind.RareWord, "apa itu LOTO ?", "sop-loto.md", "gembok merah"),
        new(SearchKind.RareWord, "lampu andon kuning artinya apa ?", "panduan-andon.md", "kuning berarti"),
        new(SearchKind.RareWord, "pengeringan POM berapa derajat ?", MaterialFile("POM"), "85 derajat"),
        new(SearchKind.RareWord, "PBT dikeringkan brp jam ?", MaterialFile("PBT"), "5 jam"),
        new(SearchKind.RareWord, "suhu barrel untuk PC berapa ?", MaterialFile("PC"), "290 derajat"),
        new(SearchKind.RareWord, "siapa yang isi checksheet TPM ?", "checksheet-tpm.md", "operator mengisi"),
        new(SearchKind.RareWord, "short shot masuk kotak apa ?", "produk-cacat.md", "kotak merah"),

        new(SearchKind.MissingCode, "apa penyebab WO-2026-9999 ?"),
        new(SearchKind.MissingCode, "WO-2026-0143 ditangani berapa jam ?"),
        new(SearchKind.MissingCode, "tekanan injeksi M-15 berapa ?"),
        new(SearchKind.MissingCode, "part ZX-1000 dipakai untuk apa ?"),
        new(SearchKind.MissingCode, "mesin M-00 kapasitasnya berapa ton ?"),

        new(SearchKind.CodeWrittenDifferently, "wo 0134 penyebabnya apa ?", ReportFile("WO-2026-0134"), "nozzle retak"),
        new(SearchKind.CodeWrittenDifferently, "m05 tekanan injeksinya brp ?", SpecFile("M-05"), "1.450 bar"),
        new(SearchKind.CodeWrittenDifferently, "part hx4410 untuk perbaikan apa ?", ReportFile("WO-2026-0131"), "seal silinder"),
        new(SearchKind.CodeWrittenDifferently, "M 08 pakai oli apa ?", SpecFile("M-08"), "ISO VG 46"),

        new(SearchKind.Conversation, "kalau karyawan kontrak ?", "kebijakan-cuti-kontrak.md", "6 hari", LeaveQuestion),
        new(SearchKind.Conversation, "cara mengajukannya gimana ?", "kebijakan-cuti.md", "atasan langsung", LeaveQuestion),
        new(SearchKind.Conversation, "brp jam perbaikannya ?", ReportFile("WO-2026-0134"), "5 jam", WorkOrderQuestion),
        new(SearchKind.Conversation, "kalau yang 0131 ?", ReportFile("WO-2026-0131"), "seal silinder", WorkOrderQuestion),
        new(SearchKind.Conversation, "kalau M-08 ?", SpecFile("M-08"), "1.600 bar", "tekanan injeksi M-05 berapa ?"),
        new(SearchKind.Conversation, "kalau jam berikutnya ?", "aturan-lembur.md", "jam berikutnya 2 kali", OvertimeQuestion),
        new(SearchKind.Conversation, "brp lama ?", MaterialFile("POM"), "2 jam", "pengeringan POM berapa derajat ?"),
        new(SearchKind.Conversation, "alarm kebakaran bunyi harus ngapain ?", "prosedur-kebakaran.md", "jalur evakuasi", LeaveQuestion),
        new(SearchKind.Conversation, "uang makan dinas berapa ?", "perjalanan-dinas.md", "Rp150.000", OvertimeQuestion),

        new(SearchKind.Version, "serah terima shift mulai berapa menit sebelumnya ?", ShiftHandover.FileName, "10 menit"),
        new(SearchKind.Version, "apa saja yang dicatat waktu serah terima shift ?", ShiftHandover.FileName, "jumlah reject"),
        new(SearchKind.Version, "siapa yang tanda tangan buku serah terima ?", ShiftHandover.FileName, "leader shift baru"),

        new(SearchKind.OffTopic, "berapa jam dari Jakarta ke Bandung ?"),
        new(SearchKind.OffTopic, "kurs dolar hari ini berapa ?"),
        new(SearchKind.OffTopic, "siapa presiden pertama Indonesia ?"),
        new(SearchKind.OffTopic, "cara bikin kopi susu gimana ?"),
        new(SearchKind.OffTopic, "film yang bagus minggu ini apa ?"),
        new(SearchKind.OffTopic, "berapa suhu di Tokyo sekarang ?"),
    ];

    private static string SpecFile(string machine) => $"spesifikasi-{machine.ToLowerInvariant()}.md";

    private static string ReportFile(string workOrder) => $"laporan-{workOrder.ToLowerInvariant()}.md";

    private static string MaterialFile(string material) => $"material-{material.ToLowerInvariant()}.md";

    private static string SupplierFile(string supplier) => $"pemasok-{supplier.ToLowerInvariant().Replace(' ', '-')}.md";
}
