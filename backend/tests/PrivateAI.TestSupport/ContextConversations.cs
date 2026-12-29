namespace PrivateAI.TestSupport;

/// <summary>What a message is, seen from the answer before it (design R2e, section 4).</summary>
public enum ContextStep
{
    /// <summary>The first message of its conversation.</summary>
    First,

    /// <summary>Asks something else of the same source: nothing of the earlier question may come along.</summary>
    New,

    /// <summary>Goes on with the earlier question: everything it does not replace comes along.</summary>
    FollowUp,

    /// <summary>Is about another source.</summary>
    OtherTopic,

    /// <summary>May be either, so the user is asked which.</summary>
    Ambiguous,
}

/// <summary>The four groups of the benchmark, each with its own criterion (design R2e, section 9).</summary>
public enum ContextGroup
{
    New,
    FollowUp,
    OtherTopic,
    Ambiguous,
}

/// <summary>One lookup, by what it must ask and must leave out; how the arguments are written is up to the model.</summary>
/// <param name="Source">The source that must answer.</param>
/// <param name="Tool">The tool, "a|b" for either; <c>null</c> for any that reads data.</param>
/// <param name="Must">
/// Arguments the call must have, "a|b" for either: "per=status" (equal), "dept~Produksi" (contains) or
/// "dari=2026-12-01..2026-12-05" (between). Any other argument that narrows the data came from an earlier question.
/// </param>
/// <param name="Chart">"pie", "bar", or "any" when a chart must be drawn; <c>null</c> when it does not matter.</param>
public sealed record ContextLookup(string Source, string? Tool, IReadOnlyList<string> Must, string? Chart = null);

/// <summary>The two questions the user may choose between: words each must have, and words of the first the second must not have.</summary>
public sealed record ContextChoices(IReadOnlyList<string> Both, IReadOnlyList<string> OnlyFirst);

/// <summary>A message and what it should lead to.</summary>
/// <param name="Source">The source that answers it; for a message about no data the one the picker should choose.</param>
/// <param name="Lookup">What must be asked; <c>null</c> for a message that is not judged.</param>
/// <param name="Choices">What the user must be offered, for an ambiguous message.</param>
/// <param name="NoData">The answer must be given without reading data: a question about what can be asked.</param>
public sealed record ContextMessage(
    string Text, string Source, ContextStep Step, ContextLookup? Lookup = null, ContextChoices? Choices = null, bool NoData = false);

/// <summary>One conversation of the benchmark; every message with something to judge must be right.</summary>
public sealed record ContextConversation(int Number, ContextGroup Group, IReadOnlyList<ContextMessage> Messages)
{
    public override string ToString() => $"{Number}: {string.Join(" > ", Messages.Select(message => message.Text))}";
}

/// <summary>
/// The thirty conversations that say whether a new question stays free of the earlier one and a follow-up keeps it (design R2e,
/// section 8). The project owner approved the right answers on 2026-12-28, before anything was changed; twenty are from their
/// own chats, as typed. "Today" is <see cref="Today"/>, the day of the maintenance simulator's data.
/// </summary>
public static class ContextConversations
{
    public const string Attendance = "attendance";
    public const string Employees = "employees";
    public const string Maintenance = "maintenance";
    public const string Chat = "chat";

    private const string ByCity = "pie chart karyawan per kota";
    private const string OnlyGudang = "kalau gudang saja ?";

    // The source finds the department under another name too, and gives the same rows.
    private const string Gudang = "dept~Gudang|karyawan~Gudang|kota~Gudang";

    // Until the day of the question or the end of the period: both give the same rows.
    private const string FromDecember = "dari=2026-12-01";
    private const string UntilDecember = "sampai=2026-12-24..2026-12-31";

    // The week before, or the seven days before: which of them is meant is not what is measured here.
    private const string FromLastWeek = "dari=2026-12-14..2026-12-17";
    private const string UntilLastWeek = "sampai=2026-12-18..2026-12-23";

    private const string Absent = "status=tidak hadir|status=tidak masuk|status~Sakit|hitung~tidak hadir|hitung~tidak masuk";
    private const string Late = "terlambat=ya|hitung~terlambat|hitung~telat";
    private const string OnLeave = "status=cuti|hitung~cuti";

    public static DateTimeOffset Today { get; } = new(2026, 12, 24, 9, 0, 0, TimeSpan.Zero);

    /// <summary>Arguments that say how the answer is shown, not which rows it is about.</summary>
    public static IReadOnlySet<string> Presentation { get; } =
        new HashSet<string>(StringComparer.Ordinal) { "per", "hitung", "jenis", "urut", "teratas", "group_by", "chart" };

    public static IReadOnlyList<ContextConversation> All { get; } =
    [
        // --- A new question: nothing of the earlier one ---
        New(1,
            First("karyawan yang tinggal di Bekasi siapa saja?", Employees),
            Asks(ByCity, ContextStep.New, OfEmployees(["per~kota"], "pie"))),
        New(2,
            First(ByCity, Employees),
            Asks(OnlyGudang, ContextStep.FollowUp, OfEmployees([Gudang])),
            Asks("siapa saja karyawan selain Produksi?", ContextStep.New, OfEmployees(["dept~Produksi|dept~Quality"]))),
        New(3,
            First("berapa karyawan di departemen Gudang?", Employees),
            Asks("berapa orang yang tidak hadir di Gudang bulan ini?", ContextStep.OtherTopic, OfAttendance([Gudang, Absent, FromDecember, UntilDecember]))),
        New(4,
            First("absensi departemen Produksi minggu lalu", Attendance),
            Asks("siapa yang terlambat bulan ini?", ContextStep.New, OfAttendance([Late, FromDecember, UntilDecember]))),
        New(5,
            First("siapa yng terlambat bulan desember 2026 ?", Attendance),
            Asks("pie chart status absensi", ContextStep.New, OfAttendance(["per~status", FromDecember, UntilDecember], "pie"))),
        New(6,
            First("karyawan yng berulang tahun hari ini ?", Employees),
            Asks("karyawan berdasarkan pendidikan pie chart ?", ContextStep.New, OfEmployees(["per~pendidikan"], "pie"))),
        New(7,
            First("karyawan yng pendidikannya sma atau smk ?", Employees),
            Asks("bikin chart karyawan berdasarkan pendidikan", ContextStep.New, OfEmployees(["per~pendidikan"], "any"))),
        New(8,
            First("suku cadang mana yang stoknya di bawah minimum?", Maintenance),
            Asks("pie work order per status", ContextStep.New, OfMaintenance("work_order_summary", ["group_by=status"], "pie"))),
        New(9,
            First("jadwal perawatan minggu depan apa saja?", Maintenance),
            Asks("jadwal perawatan minggu ini apa saja?", ContextStep.New,
                OfMaintenance("list_maintenance_schedule", ["from=2026-12-21..2026-12-24", "to=2026-12-24..2026-12-31"]))),
        New(10,
            First("data absensi K-002 1 sampai 5 Desember 2026", Attendance),
            Asks("siapa yang cuti tanggal 10 sampai 11 Desember 2026?", ContextStep.New, OfAttendance([OnLeave, "dari=2026-12-10", "sampai=2026-12-11"]))),

        // --- A follow-up: everything it does not replace ---
        FollowUp(11,
            First(ByCity, Employees),
            Asks(OnlyGudang, ContextStep.FollowUp, OfEmployees([Gudang, "per~kota"], "any"))),
        FollowUp(12,
            First(ByCity, Employees),
            Asks(OnlyGudang, ContextStep.FollowUp, OfEmployees([Gudang])),
            Asks("daftar karyawannya ?", ContextStep.FollowUp, new ContextLookup(Employees, "data_karyawan", [Gudang]))),
        FollowUp(13,
            First(ByCity, Employees),
            Asks("kalau Gudang saja?", ContextStep.FollowUp, OfEmployees([Gudang])),
            Asks("chart nya ?", ContextStep.FollowUp, OfEmployees([Gudang], "any"))),
        FollowUp(14,
            First("siapa yng terlambat bulan desember 2026 ?", Attendance),
            Asks("smua status absensi", ContextStep.New, OfAttendance([FromDecember, UntilDecember])),
            Asks("dalam chart pie", ContextStep.FollowUp, OfAttendance([FromDecember, UntilDecember], "pie"))),
        FollowUp(15,
            First("berapa orang yang tidak hadir di Gudang bulan desember 2026 ?", Attendance),
            Asks("siapa saja ?", ContextStep.FollowUp, OfAttendance([Gudang, Absent, FromDecember, UntilDecember]))),
        FollowUp(16,
            First("bikin pie data absensi desember 2026 berdasarkan status absen", Attendance),
            Asks("smua department", ContextStep.FollowUp, OfAttendance([FromDecember, UntilDecember], "pie"))),
        FollowUp(17,
            First("pie work order per status", Maintenance),
            Asks("yng done apa saja ?", ContextStep.FollowUp, OfMaintenance("list_work_orders", ["status=done"]))),
        FollowUp(18,
            First("pie work order per status", Maintenance),
            Asks("bikin pie chartnya", ContextStep.FollowUp, OfMaintenance("work_order_summary", ["group_by=status"], "pie"))),
        FollowUp(19,
            First("data absensi K-002 1 sampai 5 Desember 2026", Attendance),
            Asks("bikin pie untuk november 2026", ContextStep.FollowUp, OfAttendance(["karyawan~K-002", "dari=2026-11-01", "sampai=2026-11-30"], "pie"))),
        FollowUp(20,
            First("work order mana yang masih terbuka?", Maintenance),
            Asks("yang prioritas tinggi aja", ContextStep.FollowUp, OfMaintenance("list_work_orders", ["status=open", "priority=high"])),
            Asks("kalau di M-03?", ContextStep.FollowUp, OfMaintenance("list_work_orders", ["status=open", "priority=high", "asset=M-03"]))),

        // --- Another topic: another source, and nothing of the earlier question ---
        OtherTopic(21,
            First(ByCity, Employees),
            Asks(OnlyGudang, ContextStep.FollowUp, lookup: null),
            Asks("siapa yang terlambat di bulan Desember 2026?", ContextStep.OtherTopic, OfAttendance([Late, FromDecember, UntilDecember]))),
        OtherTopic(22,
            First("siapa yang terlambat di bulan Desember 2026?", Attendance),
            Asks("mesin apa saja yang sedang rusak?", ContextStep.OtherTopic, OfMaintenance("list_assets", ["status=down"]))),
        OtherTopic(23,
            First("mesin apa saja yang sedang rusak?", Maintenance),
            new ContextMessage("kamu bisa bantu apa saja?", Chat, ContextStep.OtherTopic, NoData: true)),
        OtherTopic(24,
            First("berapa hari cuti tahunan untuk karyawan tetap?", Chat),
            Asks("siapa yang cuti minggu lalu?", ContextStep.OtherTopic, OfAttendance([OnLeave, FromLastWeek, UntilLastWeek]))),
        OtherTopic(25,
            First("siapa saja karyawan Gudang?", Employees),
            Asks("suku cadang mana yang stoknya di bawah minimum?", ContextStep.OtherTopic, OfMaintenance("list_spare_parts", ["below_minimum=true"])),
            Asks("bikin bar chart-nya", ContextStep.FollowUp, OfMaintenance("list_spare_parts", ["below_minimum=true"]))),

        // --- Either: the user is asked ---
        Ambiguous(26,
            First("absensi departemen Produksi minggu lalu", Attendance),
            Offers("siapa yang sakit?", Attendance, both: ["sakit", "minggu lalu"], onlyFirst: ["Produksi"])),
        Ambiguous(27,
            First("siapa saja karyawan Gudang?", Employees),
            Offers("berapa yang lulusan S1?", Employees, both: ["S1"], onlyFirst: ["Gudang"])),
        Ambiguous(28,
            First(ByCity, Employees),
            Asks(OnlyGudang, ContextStep.FollowUp, OfEmployees([Gudang])),
            Offers("siapa yang paling lama bekerja?", Employees, both: ["paling lama"], onlyFirst: ["Gudang"])),
        Ambiguous(29,
            First("data absensi K-002 Desember 2026", Attendance),
            Offers("berapa yang terlambat?", Attendance, both: ["terlambat", "Desember 2026"], onlyFirst: ["K-002"])),
        Ambiguous(30,
            First("work order M-03 yang masih terbuka", Maintenance),
            Offers("mana yang prioritas tinggi?", Maintenance, both: ["prioritas tinggi"], onlyFirst: ["M-03", "terbuka"])),
    ];

    private static ContextConversation New(int number, params ContextMessage[] messages) => new(number, ContextGroup.New, messages);

    private static ContextConversation FollowUp(int number, params ContextMessage[] messages) => new(number, ContextGroup.FollowUp, messages);

    private static ContextConversation OtherTopic(int number, params ContextMessage[] messages) => new(number, ContextGroup.OtherTopic, messages);

    private static ContextConversation Ambiguous(int number, params ContextMessage[] messages) => new(number, ContextGroup.Ambiguous, messages);

    private static ContextMessage First(string text, string source) => new(text, source, ContextStep.First);

    /// <summary>A message with the lookup it must lead to; one that is not judged only says it is about the employees, as every such message is.</summary>
    private static ContextMessage Asks(string text, ContextStep step, ContextLookup? lookup) => new(text, lookup?.Source ?? Employees, step, lookup);

    private static ContextMessage Offers(string text, string source, IReadOnlyList<string> both, IReadOnlyList<string> onlyFirst) =>
        new(text, source, ContextStep.Ambiguous, Choices: new ContextChoices(both, onlyFirst));

    private static ContextLookup OfEmployees(IReadOnlyList<string> must, string? chart = null) => new(Employees, Tool: null, must, chart);

    private static ContextLookup OfAttendance(IReadOnlyList<string> must, string? chart = null) => new(Attendance, Tool: null, must, chart);

    private static ContextLookup OfMaintenance(string tool, IReadOnlyList<string> must, string? chart = null) => new(Maintenance, tool, must, chart);
}
