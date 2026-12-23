using System.Globalization;
using System.Text.RegularExpressions;
using PrivateAI.Application.Querying;
using PrivateAI.Domain.Conversations;

namespace PrivateAI.Application.Attendance;

/// <summary>
/// What the attendance catalogs share, the days (<see cref="AttendanceFields"/>) and the HR system's monthly counts
/// (<see cref="AttendanceSummaryFields"/>): the status, department and month fields, what can be counted of the
/// statuses, and which charts make sense of attendance.
/// </summary>
internal static partial class AttendanceCatalogParts
{
    public const string DepartmentArgument = "dept";
    public const string StatusArgument = "status";
    public const string MonthArgument = "bulan";

    public const string Present = "Hadir";
    public const string Sick = "Sakit";
    public const string Leave = "Cuti";

    /// <summary>The note for a pie per another field without a status: it is drawn per status (scenario D6).</summary>
    public const string PieSplitByStatusNote =
        "A pie chart of all days can only be split by status or by department, so the split by status was drawn.";

    // Words for attendance in general: status = "kehadiran" asks for every status, not for the days present.
    private static readonly HashSet<string> AnyStatus =
        new(StringComparer.Ordinal) { "kehadiran", "status kehadiran", "absensi", "status absensi", "attendance", "presensi", "semua status" };

    // Self-aliases too: a status is read also when the period holds none of it (no sick day this week).
    private static readonly Dictionary<string, IReadOnlyList<string>> StatusAliases = new(StringComparer.Ordinal)
    {
        ["hadir"] = [Present],
        ["masuk"] = [Present],
        ["present"] = [Present],
        ["sakit"] = [Sick],
        ["sick"] = [Sick],
        ["cuti"] = [Leave],
        ["leave"] = [Leave],
        ["tidak hadir"] = [Sick, Leave],
        ["tidak masuk"] = [Sick, Leave],
        ["absen"] = [Sick, Leave],
        ["absent"] = [Sick, Leave],
        ["ketidakhadiran"] = [Sick, Leave],
        ["sakit dan cuti"] = [Sick, Leave],
        ["sakit atau cuti"] = [Sick, Leave],
    };

    /// <summary>The statuses, in the order counts and charts show them.</summary>
    public static IReadOnlyList<string> Statuses { get; } = [Present, Sick, Leave];

    public static string Label(AttendanceStatus status) => status switch
    {
        AttendanceStatus.Present => Present,
        AttendanceStatus.Sick => Sick,
        AttendanceStatus.Leave => Leave,
        _ => throw new ArgumentOutOfRangeException(nameof(status), status, "Unknown attendance status."),
    };

    /// <summary>
    /// Hadir, Sakit or Cuti; "tidak hadir" (and "absen") is Sakit and Cuti. "yang sakit", "hari sakit" and "status
    /// sakit" are read as "sakit"; "kehadiran" asks for every status.
    /// </summary>
    public static CategoryField<T> StatusField<T>(Func<T, AttendanceStatus> status) =>
        new(StatusArgument, "status", ["status kehadiran", "status absensi", "keterangan", "attendance status"],
            item => Label(status(item)), Statuses, CleanStatus, StatusAliases, text => AnyStatus.Contains(QueryText.Words(text)));

    public static CategoryField<T> DepartmentField<T>(Func<T, string?> department) =>
        new(DepartmentArgument, "departemen", ["departemen", "department", "departement", "divisi", "bagian", "unit"], department);

    /// <summary>The month as "2026-12", so months sort in time order.</summary>
    public static CategoryField<T> MonthField<T>(Func<T, DateOnly> date) =>
        new(MonthArgument, "bulan", ["month", "bulanan", "monthly"], item => date(item).ToString("yyyy-MM", CultureInfo.InvariantCulture));

    /// <summary>What can be counted of the statuses in every group: "jumlah hadir", "persen kehadiran", "jumlah tidak hadir".</summary>
    public static IReadOnlyList<Condition<T>> StatusConditions<T>(CategoryField<T> status) =>
    [
        new("hadir", ["kehadiran", "present", "presence"], status, Present),
        new("sakit", ["sick"], status, Sick),
        new("cuti", ["leave"], status, Leave),
        new("tidak hadir", ["absen", "tidak masuk", "absent", "ketidakhadiran", "sakit dan cuti", "sakit atau cuti"], status, "tidak hadir"),
    ];

    /// <summary>
    /// The charts of all days that say something (scenarios D2, D4 and D6): a pie per department shows the days present,
    /// a pie per another field is drawn per status, and bars are split per status. Not when the question narrowed the
    /// days (a status, or late): then the chart is drawn as asked.
    /// </summary>
    /// <param name="narrowing">The fields whose filter narrows the days: the status, and yes-or-no fields such as terlambat.</param>
    public static QuerySpec<T> ChartRules<T>(QuerySpec<T> spec, CategoryField<T> status, Field<T> department, Condition<T> present, IReadOnlyList<Field<T>> narrowing)
    {
        // "hadir, sakit, cuti, tidak hadir" keeps every day, so it narrows nothing (measured with llama3.1:8b for "pie
        // chart karyawan … berdasarkan status absensi", 1 of 2: the pie was drawn per employee).
        if (spec.Filters.Any(filter => filter.Field == status && status.NamesEveryRanked(filter.Text)))
        {
            spec = spec with { Filters = [.. spec.Filters.Where(filter => filter.Field != status || !status.NamesEveryRanked(filter.Text))] };
        }

        // A pie shows the parts of a whole, so a pie of the share present is the pie of the days, where that share is the
        // Hadir slice (measured with llama3.1:8b for "pie chart karyawan … berdasarkan status absensi", 1 of 2:
        // hitung="persen hadir" drew bars, and the answer said it could not show a pie).
        if (spec.Chart == ChartKind.Pie && spec.Measure.Kind == MeasureKind.Percent)
        {
            spec = spec with { Measure = new Measure<T>(MeasureKind.Count, null) };
        }

        if (spec.Chart is not { } chart || spec.GroupBy is not [var per] || spec.Measure.Kind != MeasureKind.Count || per == status
            || spec.Filters.Any(filter => narrowing.Contains(filter.Field)))
        {
            return spec;
        }

        return chart switch
        {
            ChartKind.Pie when per == department => spec with
            {
                Measure = new Measure<T>(MeasureKind.CountWhere, null, present),
                ChartNotes = [.. spec.ChartNotes, $"The pie chart shows the days present (hadir) per {department.Label}: a pie of all days mostly shows how large each {department.Label} is."],
            },
            ChartKind.Pie => spec with { GroupBy = [status], ChartNotes = [.. spec.ChartNotes, PieSplitByStatusNote] },
            _ => spec with { GroupBy = [per, status] },
        };
    }

    /// <summary>"Hadir 14; sakit 0; cuti 0" without names: per status, what the members count.</summary>
    public static string PerStatus<T>(FieldCatalog<T> catalog, IReadOnlyList<T> members, Func<T, AttendanceStatus> status) =>
        string.Join("; ", Enum.GetValues<AttendanceStatus>().Select(each =>
            string.Create(CultureInfo.InvariantCulture, $"{Label(each).ToLowerInvariant()} {catalog.Weigh(members.Where(member => status(member) == each))}")));

    private static string CleanStatus(string text) => LeadWords().Replace(text.Trim(), string.Empty);

    // "yang sakit", "hari sakit", "status sakit": the status is the last word.
    [GeneratedRegex(@"^(?:(?:yang|yng|hari|status)\s+)+", RegexOptions.IgnoreCase)]
    private static partial Regex LeadWords();
}
