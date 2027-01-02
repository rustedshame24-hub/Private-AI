namespace PrivateAI.QualityTests.Chat;

/// <summary>
/// One message and the answer source it belongs to (docs/arsitektur/03-hasil-ukur.md ("Pemilih sumber jawaban"), section 4).
/// </summary>
/// <param name="Message">What the user wrote.</param>
/// <param name="Previous">The answer source of the question before it in the conversation; null for a first message.</param>
/// <param name="DocumentsReady">False when no document is ready, so "dokumen" is not offered.</param>
/// <param name="Expected">The right answer source.</param>
/// <param name="Group">For the report: which kind of question.</param>
/// <param name="AlsoRight">A second source that is just as right, for a message that is truly ambiguous.</param>
internal sealed record PickerCase(
    string Message, string? Previous, bool DocumentsReady, string Expected, string Group, string? AlsoRight = null)
{
    public bool IsRight(string chosen) => chosen == Expected || chosen == AlsoRight;
}

/// <summary>
/// The questions of the existing quality tests (documents, attendance, employees), with the source each was asked
/// with, plus new ones: plain chat, look-alike pairs, a change of topic, and no documents ready.
/// </summary>
internal static class AnswerSourcePickerDataset
{
    public const string ChatLabel = "biasa";
    public const string DocumentsLabel = "dokumen";
    public const string AttendanceLabel = "absensi";
    public const string EmployeesLabel = "karyawan";

    /// <summary>The connector of customers/demo/connectors/maintenance.json: its id is its name in the picker.</summary>
    public const string MaintenanceLabel = "maintenance";

    private static readonly PickerCase[] AskedWithDocuments =
    [
        // RagAnswerQualityTests: answerable, distractors (a related passage exists), and off-topic.
        .. First(DocumentsLabel, "dokumen",
            "Berapa hari cuti tahunan untuk karyawan tetap?",
            "Suhu barrel harus turun sampai berapa sebelum mold diganti?",
            "Lembur paling banyak berapa jam dalam seminggu?",
            "Berapa uang makan harian untuk dinas dalam kota?",
            "Kalau reject di atas berapa persen line harus dihentikan?",
            "How many days of annual leave do permanent employees get?",
            "Berapa lama cuti melahirkan untuk karyawan perempuan?",
            "Berapa kali upah lembur di hari libur nasional?",
            // New, about the other handbook files (prosedur-kebakaran, reset-kata-sandi, k3-produksi, bahan-baku).
            "Apa yang harus dilakukan kalau ada kebakaran di area produksi?",
            "Bagaimana cara reset kata sandi akun kantor?",
            "APD apa saja yang wajib dipakai di area produksi?",
            "Berapa lama bahan baku boleh disimpan di gudang?"),
        .. First(ChatLabel, "biasa",
            "Bagaimana resep rendang padang?",
            "Siapa presiden pertama Indonesia?",
            "buatkan email izin sakit yang sopan untuk atasan",
            "terjemahkan ke bahasa Inggris: rapat diundur besok pagi",
            "jelaskan apa itu machine learning dengan bahasa sederhana",
            "kamu bisa bantu apa saja?",
            "berapa 15% dari 2.400.000?",
            "tolong rangkum: Rapat produksi membahas target bulan depan dan jadwal perawatan mesin.",
            "buat pengumuman libur akhir tahun untuk karyawan",
            // Decision 7 of the design: without context, the answer lists what can be asked.
            "ada pilihan chart apa aja?"),
        .. First(ChatLabel, "salam", "Halo, apa kabar?", "selamat pagi", "terima kasih ya"),
        new("terima kasih", AttendanceLabel, true, ChatLabel, "salam"),
        new("terima kasih", EmployeesLabel, true, ChatLabel, "salam"),

        // AttendanceAnswerQualityTests and the attendance question of EmployeeScenarioQualityTests.
        .. First(AttendanceLabel, "absensi",
            "Minta data absensi nik K-003 tanggal 15 Desember 2026",
            "Siapa saja yang sakit di minggu pertama Desember 2026?",
            "Bagaimana absensi departemen Gudang pada 7 Desember 2026?",
            "Tolong cek absensi karyawan dengan nik 0098383 pada 12 januari 2026",
            "Selama Desember 2026, Budi Santoso terlambat berapa kali?",
            "Kemarin siapa yang cuti?",
            "Buatkan pie chart karyawan bulan Desember 2026 berdasarkan status absensi",
            "Tampilkan grafik batang kehadiran setiap pegawai selama Desember 2026",
            "Bikinkan diagram batang absensi per departemen bulan Desember 2026",
            "tampilkan data absensi desember 2026 pie per department",
            "Buatkan pie chart absensi per tanggal minggu pertama Desember 2026",
            "Buatkan pie hari tidak hadir per departemen bulan Desember 2026",
            "Siapa karyawan yang paling sering datang terlambat di bulan Desember 2026?",
            "Berapa persen tingkat kehadiran masing-masing departemen selama Desember 2026?",
            "Pada bulan Desember 2026, di hari apa paling banyak karyawan yang tidak masuk?",
            "Tampilkan absensi karyawan berpendidikan S1 yang terlambat selama Desember 2026",
            "tampilkan data absensi karyawan K-002 tanggal 1 sampai 5 desember 2026",
            "tampilkan data absensi karyawan K-002 desember 2026",
            "siapa aja yng tidak hadir bagian gudang bulan desember"),
        // The first message of a follow-up conversation; without the conversation it could be either.
        new("kalau per department bulan des 2026 pie ?", null, true, AttendanceLabel, "ambigu", EmployeesLabel),
        .. After(AttendanceLabel, AttendanceLabel, "absensi lanjutan",
            "bikin pie",
            "bikin pie untuk november 2026",
            "kalau Produksi?",
            "siapa yang cuti tanggal 10 sampai 11 Desember 2026?",
            "mksdnya per status kehadiran perdepartment yng tidak hadir",
            "ada pilihan chart apa aja?"),

        // The employee questions of AttendanceAnswerQualityTests and EmployeeScenarioQualityTests.
        .. First(EmployeesLabel, "karyawan",
            "saya mau data employeenya nik,nama",
            "data karyawan departemen Gudang beserta lulusan, tanggal masuk dan alamatnya",
            "bisa bikin summary jumlah karyawan bedasarkan masa kerja misalnya 1 tahun, 2 tahun berapa byk",
            "buatkan diagram batang jumlah pegawai per lama kerja",
            "siapa karyawan yng ulang tahun bulan ini",
            "karyawan yang tinggal di kota Bekasi siapa saja?",
            "siapa saja pegawai yang pendidikannya D3?",
            "karyawan yng umurnya diatas 50",
            "siapa karyawan yng kerja sudah lebih 2 tahun",
            "bikin chart bedasarkan umur",
            "bikin chart bedasarkan pendidikan",
            "rata-rata umur karyawan per departemen",
            "siapa yang paling lama bekerja?",
            "karyawan lulusan S1 yang tinggal di Bekasi",
            "siapa saja karyawan selain Produksi?",
            "data karyawan K-002",
            "pegawai yang tinggal di Karawang",
            "siapa lulusan ITB?",
            "yang tinggal di Perum Griya Asri siapa?",
            "karyawan yang usianya 40 tahun ke atas",
            "yang masuk tahun 2020 siapa?",
            "yang masuk sebelum 2018",
            "karyawan kelahiran 90-an",
            "yang tinggal di Bekasi atau Cikarang",
            "siapa yang belum ada tanggal lahirnya?",
            "karyawan termuda",
            "3 karyawan yang terakhir masuk",
            "urutkan karyawan Produksi dari yang tertua",
            "jumlah pegawai Gudang per lama kerja",
            "berapa karyawan per departemen?",
            "berapa pegawai per kota?",
            "jumlah karyawan per pendidikan",
            "berapa persen karyawan lulusan S1?",
            "karyawan per kelompok umur",
            "berapa karyawan masuk tiap tahun?",
            "pendidikan per departemen",
            "rata-rata umur karyawan",
            "rata-rata masa kerja per departemen",
            "siapa yang tertua di tiap departemen?",
            "pie chart karyawan per kota",
            "grafik pendidikan per departemen",
            "pie rata-rata umur per departemen",
            "pie karyawan per tahun masuk",
            "karyawan yng ulang tahun hari ini ?",
            "ulang tahun karyawan minggu depan",
            "siapa yang ulang tahun kerja bulan depan?",
            "siapa yang genap 5 tahun bekerja tahun depan?",
            "karyawan departemen Keuangan",
            "berapa karyawan per ukuran sepatu?",
            "data karyawan K-002 dan absensinya",
            "coba summary karyawan yng umurnya diatas 30",
            "siapa saja karyawan Gudang?"),
        .. After(EmployeesLabel, EmployeesLabel, "karyawan lanjutan",
            "bikin jd table saja",
            "bikin chart bedasarkan umur",
            "kalau Produksi?",
            "yang lulusan D3 saja",
            "kalau umurnya?"),

        // New: a change of topic in the middle of a conversation.
        new("bisa bikin summary jumlah karyawan bedasarkan masa kerja", AttendanceLabel, true, EmployeesLabel, "pindah topik"),
        new("berapa hari cuti tahunan?", AttendanceLabel, true, DocumentsLabel, "pindah topik"),
        new("siapa yang paling lama bekerja?", AttendanceLabel, true, EmployeesLabel, "pindah topik"),
        new("siapa yang tidak hadir kemarin?", EmployeesLabel, true, AttendanceLabel, "pindah topik"),
        new("berapa jam lembur maksimal seminggu menurut aturan?", EmployeesLabel, true, DocumentsLabel, "pindah topik"),
        new("buatkan email undangan rapat untuk besok", AttendanceLabel, true, ChatLabel, "pindah topik"),
        new("berapa karyawan di departemen Gudang?", DocumentsLabel, true, EmployeesLabel, "pindah topik"),
        new("siapa yang terlambat minggu ini?", DocumentsLabel, true, AttendanceLabel, "pindah topik"),
        // Measured end to end: a correction that names attendance after an employee answer stayed with karyawan.
        new("mksdnya per status kehadiran perdepartment yng tidak hadir", EmployeesLabel, true, AttendanceLabel, "pindah topik"),

        // New: look-alike pairs.
        // "Jam masuk" is attendance, "tahun masuk" is not (measured: the first went to karyawan).
        .. First(AttendanceLabel, "jam masuk", "rata-rata jam masuk per karyawan Desember 2026", "bar chart rata-rata jam masuk tiap karyawan Desember 2026", "jam berapa rata-rata Budi datang bulan ini?"),
        .. First(EmployeesLabel, "jam masuk", "karyawan yang masuk tahun 2018 siapa saja?"),
        .. First(AttendanceLabel, "pasangan", "siapa yang cuti minggu lalu?", "berapa orang yang tidak hadir di Gudang bulan ini?", "jam berapa Budi pulang kemarin?"),
        .. First(DocumentsLabel, "pasangan", "berapa hari cuti tahunan yang didapat karyawan baru?"),
        .. First(EmployeesLabel, "pasangan", "berapa karyawan di departemen Gudang?", "Budi lulusan mana?", "kapan Budi mulai bekerja?"),

        // New: no document is ready, so "dokumen" is not offered.
        new("Berapa hari cuti tahunan untuk karyawan tetap?", null, false, ChatLabel, "tanpa dokumen"),
        new("Apa yang harus dilakukan kalau ada kebakaran di area produksi?", null, false, ChatLabel, "tanpa dokumen"),
        new("Lembur paling banyak berapa jam dalam seminggu?", null, false, ChatLabel, "tanpa dokumen"),
    ];

    /// <summary>
    /// Company documents whose topics the picker's description of "dokumen" (rules, policies, SOPs, allowances,
    /// safety, machines, materials, accounts) does not name, uploaded next to the handbook for step 4c of the design
    /// (section 3.9): only the search tells the picker they exist.
    /// </summary>
    public static IReadOnlyList<(string FileName, string Text)> OtherDocuments { get; } =
    [
        ("notulen-rapat-produksi.md",
            "# Notulen rapat produksi, 10 Desember 2026\n\nHadir: kepala produksi, kepala QC, kepala gudang.\n\n" +
            "Keputusan rapat:\n1. Target line 2 naik menjadi 1.200 unit per shift mulai 4 Januari 2027.\n" +
            "2. Uji coba shift malam di line 3 dimulai 11 Januari 2027.\n3. Pembelian dua unit forklift baru untuk gudang disetujui."),
        ("jadwal-bus-karyawan.md",
            "# Jadwal bus antar-jemput karyawan\n\nRute Bekasi: berangkat pukul 06.15 dari Terminal Bekasi.\n" +
            "Rute Cikarang: berangkat pukul 06.30 dari Stasiun Cikarang.\n" +
            "Bus pulang berangkat pukul 17.15 dari lobi pabrik, dan pukul 20.15 untuk yang lembur."),
        ("spesifikasi-pompa-pa200.md",
            "# Spesifikasi pompa air seri PA-200\n\nDaya listrik 250 watt. Debit maksimal 30 liter per menit. " +
            "Daya dorong 25 meter. Berat 6,5 kg. Garansi resmi 2 tahun."),
    ];

    /// <summary>Questions answered only by <see cref="OtherDocuments"/>.</summary>
    private static readonly PickerCase[] AboutOtherDocuments =
    [
        .. First(DocumentsLabel, "dokumen lain",
            "apa saja keputusan rapat produksi tanggal 10 Desember?",
            "target line 2 jadi berapa mulai Januari?",
            "jam berapa bus karyawan rute Bekasi berangkat?",
            "bus pulang berangkat jam berapa?",
            "berapa debit pompa PA-200?",
            "garansi pompa PA-200 berapa lama?"),
    ];

    /// <summary>
    /// The maintenance connector as a fifth source (plan of 2026-12-24, Task 25): questions of its quality test worded
    /// differently, look-alikes that belong to another source, follow-ups and changes of topic. The two examples of
    /// maintenance.json are left out, so the result is not learnt by heart.
    /// </summary>
    private static readonly PickerCase[] AboutTheConnector =
    [
        .. First(MaintenanceLabel, "maintenance",
            "mesin apa saja yang sedang rusak?",
            "detail WO-2026-0136",
            "berapa downtime per mesin bulan ini?",
            "jumlah work order per status",
            "pie work order per status",
            "perawatan mana yang sudah terlambat?",
            "kapan M-03 terakhir diservis?",
            "suku cadang mana yang stoknya di bawah minimum?",
            "stok bearing 6208 tinggal berapa?",
            "work order prioritas tinggi yang belum selesai",
            "downtime per teknisi bulan November",
            "mesin di Lini B apa saja?",
            "breakdown apa saja yang terjadi minggu ini?",
            "jadwal perawatan mesin minggu depan",
            "work order teknisi Agus",
            "berapa mesin yang rusak?",
            "grafik downtime per lini bulan ini",
            "work order yang menunggu suku cadang"),
        // Look-alikes that belong to another source.
        new("prosedur perawatan mesin press", null, true, DocumentsLabel, "maintenance pasangan"),
        new("teknisi yang tidak hadir hari ini", null, true, AttendanceLabel, "maintenance pasangan"),
        new("berapa karyawan di bagian maintenance?", null, true, EmployeesLabel, "maintenance pasangan"),
        .. After(MaintenanceLabel, MaintenanceLabel, "maintenance lanjutan",
            "kalau bulan lalu?",
            "yang di M-02 saja",
            "bikin pie",
            "yang prioritas tinggi saja"),
        new("oke makasih", MaintenanceLabel, true, ChatLabel, "salam"),
        new("siapa yang cuti kemarin?", MaintenanceLabel, true, AttendanceLabel, "pindah topik"),
        new("ada work order yang masih terbuka di M-05?", AttendanceLabel, true, MaintenanceLabel, "pindah topik"),
    ];

    /// <summary>
    /// Every question above, and every attendance and employee question again without a ready document: the
    /// picker's instructions then leave out the documents rules. Measured end to end before this was added:
    /// four attendance questions naming karyawan or pegawai went to karyawan only when no document was ready.
    /// </summary>
    public static IReadOnlyList<PickerCase> FourSourceCases { get; } =
    [
        .. AskedWithDocuments,
        .. AboutOtherDocuments,
        .. AskedWithDocuments
            .Where(one => one.DocumentsReady && one.Previous != DocumentsLabel && one.Expected is AttendanceLabel or EmployeesLabel)
            .Select(one => one with { DocumentsReady = false, Group = $"{one.Group}, tanpa dokumen" }),
    ];

    /// <summary>The connector's questions, and its own questions again without a ready document.</summary>
    public static IReadOnlyList<PickerCase> ConnectorCases { get; } =
    [
        .. AboutTheConnector,
        .. AboutTheConnector
            .Where(one => one.Previous is null && one.Expected == MaintenanceLabel)
            .Select(one => one with { DocumentsReady = false, Group = $"{one.Group}, tanpa dokumen" }),
    ];

    /// <summary>Every question: the four built-in sources' and the connector's.</summary>
    public static IReadOnlyList<PickerCase> Cases { get; } = [.. FourSourceCases, .. ConnectorCases];

    private static IEnumerable<PickerCase> First(string expected, string group, params string[] messages) =>
        messages.Select(message => new PickerCase(message, null, true, expected, group));

    private static IEnumerable<PickerCase> After(string previous, string expected, string group, params string[] messages) =>
        messages.Select(message => new PickerCase(message, previous, true, expected, group));
}
