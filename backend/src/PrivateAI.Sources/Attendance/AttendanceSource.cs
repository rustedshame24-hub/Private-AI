using PrivateAI.SharedKernel.Chat;

namespace PrivateAI.Sources.Attendance;

/// <summary>Attendance ("Absensi"): the HR system's days, through <see cref="AttendanceToolbox"/>.</summary>
public sealed class AttendanceSource(AttendanceToolbox toolbox) : IAnswerSource
{
    // With the charts: asked "ada pilihan chart apa aja?", llama3.1:8b said it could not know (measured).
    public AnswerSourceInfo Info { get; } = new(
        BuiltInSources.Attendance,
        "Absensi",
        About: "Model mengambil data absensi dari sistem HR: jam masuk dan pulang, hadir, sakit, cuti. Bisa juga grafik: pie per status atau departemen, atau batang per karyawan, departemen, atau tanggal.",
        System: HrToolParts.SystemName);

    public PickerGuide Guide { get; } = new(
        Order: 10,
        Name: "absensi",
        Description: "attendance in the HR system, day by day: who was present (hadir), sick (sakit), on leave (cuti), absent (tidak hadir, tidak masuk) or late (terlambat) on which dates, clock-in and clock-out times, and counts, percentages and charts of attendance.",
        Rules:
        [
            new(10, "Leave or absence of employees on dates is absensi; how many leave days the rules give is dokumen.", BuiltInSources.Documents),
            new(20, "Attendance is absensi even when the message says karyawan or pegawai: who was present, sick, on leave, absent or late, and lists, counts and charts of that."),
        ],
        Examples:
        [
            new(10, "\"siapa yang izin sakit hari Senin?\" -> absensi"),
            new(11, "\"grafik keterlambatan per departemen bulan lalu\" -> absensi"),
        ]);

    public SourceCapability Capability { get; } = new(
        Order: 20,
        Text: "Attendance (absensi): who was present, sick, on leave, absent or late on which dates, clock-in and clock-out times, and counts and percentages.",
        Charts: "attendance");

    public Task<SourceAnswer> PrepareAsync(SourceQuestion question, CancellationToken cancellationToken) =>
        Task.FromResult<SourceAnswer>(new ToolAnswer(toolbox));
}
