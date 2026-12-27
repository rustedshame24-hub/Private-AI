using System.Globalization;
using System.Text.RegularExpressions;
using PrivateAI.Sources.Employees;
using PrivateAI.Sources.Querying;

namespace PrivateAI.Sources.Attendance;

/// <summary>
/// What can be asked about attendance days (scenarios A–D of docs/arsitektur/03-hasil-ukur.md ("Query absensi")): the HR
/// system's records, what the code works out from them (terlambat, tanpa absen pulang, the day, week and month) and the
/// employee's details joined by NIK. Counts per employee or department name the late days and absences themselves, so
/// the model never works them out.
/// </summary>
internal sealed partial class AttendanceFields : FieldCatalog<AttendanceRow>
{
    public const string EmployeeArgument = "karyawan";
    public const string DateArgument = "tanggal";
    public const string LateArgument = "terlambat";
    public const string NoClockOutArgument = "tanpa_absen_pulang";
    public const string ClockInArgument = "jam_masuk";
    public const string ClockOutArgument = "jam_pulang";
    public const string MinutesLateArgument = "menit_terlambat";
    public const string DayArgument = "hari";
    public const string WeekArgument = "minggu";

    /// <inheritdoc cref="AttendanceCatalogParts.PieSplitByStatusNote"/>
    public const string PieSplitByStatusNote = AttendanceCatalogParts.PieSplitByStatusNote;

    private const string NotRecorded = "tidak tercatat";

    // Longer lists of days or names in a group line are only counted.
    private const int MaxListed = 10;

    private static readonly string[] DayNames = ["Minggu", "Senin", "Selasa", "Rabu", "Kamis", "Jumat", "Sabtu"];

    private static readonly string[] Weekdays = ["Senin", "Selasa", "Rabu", "Kamis", "Jumat", "Sabtu", "Minggu"];

    // The fields read from the employee's details, joined by NIK only when a question uses one of them.
    private static readonly HashSet<string> EmployeeDetailArguments = new(StringComparer.Ordinal)
    {
        EmployeeFields.EducationLevelArgument, EmployeeFields.CityArgument, EmployeeFields.EducationArgument,
        EmployeeFields.AgeArgument, EmployeeFields.ServiceArgument,
    };

    private readonly TimeOnly _lateAfter;

    public AttendanceFields(AttendanceOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);
        _lateAfter = options.LateAfter;

        EmployeeField = new TextField<AttendanceRow>(EmployeeArgument, "karyawan", ["nik", "nama", "name", "nama karyawan", "employee", "pegawai"],
            row => row.Record.EmployeeName,
            (row, asked) => EmployeeFields.IsEmployee(row.Record.EmployeeNumber, row.Record.EmployeeName, asked),
            splitValues: true, ignores: EmployeeFields.IsRequest,
            groupKey: row => row.Record.EmployeeNumber, groupLabel: Who);
        DateField = new DateField<AttendanceRow>(DateArgument, "tanggal", ["tgl", "date", "harian", "per hari"], row => row.Record.Date, canGroup: true);
        StatusField = AttendanceCatalogParts.StatusField<AttendanceRow>(row => row.Record.Status);
        var department = AttendanceCatalogParts.DepartmentField<AttendanceRow>(row => row.Record.Department);
        var late = new FlagField<AttendanceRow>(LateArgument, "terlambat", ["telat", "late", "datang terlambat"], (row, _) => IsLate(row.Record));
        var noClockOut = new FlagField<AttendanceRow>(NoClockOutArgument, "tanpa absen pulang",
            ["lupa absen pulang", "tidak absen pulang", "tanpa jam pulang", "no clock out"], (row, _) => HasNoClockOut(row.Record));
        Fields =
        [
            EmployeeField,
            department,
            DateField,
            StatusField,
            late,
            noClockOut,
            Clock(ClockInArgument, "jam masuk", ["clock in", "jam datang", "datang"], row => row.Record.ClockIn),
            Clock(ClockOutArgument, "jam pulang", ["clock out", "jam keluar"], row => row.Record.ClockOut),
            new NumberField<AttendanceRow>(MinutesLateArgument, "menit terlambat", ["lama terlambat", "minutes late", "menit telat"],
                (row, _) => MinutesLate(row.Record), "menit", canGroup: false),
            new CategoryField<AttendanceRow>(DayArgument, "hari", ["nama hari", "day", "weekday"],
                row => DayNames[(int)row.Record.Date.DayOfWeek], Weekdays),
            new CategoryField<AttendanceRow>(WeekArgument, "minggu", ["pekan", "week", "mingguan", "weekly"], row => Week(row.Record.Date)),
            AttendanceCatalogParts.MonthField<AttendanceRow>(row => row.Record.Date),
            new CategoryField<AttendanceRow>(EmployeeFields.EducationLevelArgument, "pendidikan",
                ["jenjang", "jenjang pendidikan", "tingkat pendidikan", "pendidikan terakhir", "education", "ijazah"],
                row => row.Employee?.EducationLevel, EmployeeFields.EducationLadder),
            new CategoryField<AttendanceRow>(EmployeeFields.CityArgument, "kota", ["city", "domisili", "tempat tinggal", "tinggal"],
                row => row.Employee?.City, clean: EmployeeFields.CleanCity),
            new TextField<AttendanceRow>(EmployeeFields.EducationArgument, "lulusan", ["almamater", "kampus", "universitas", "sekolah", "jurusan"],
                row => row.Employee?.Education),
            new NumberField<AttendanceRow>(EmployeeFields.AgeArgument, "umur", ["usia", "age", "kelompok umur", "kelompok usia"],
                (row, context) => Years(row.Employee?.BirthDate, context), "tahun", EmployeeFields.AgeGroupYears,
                explain: context => string.Create(CultureInfo.InvariantCulture,
                    $"whole years on {context.Today:yyyy-MM-dd}, in groups of {EmployeeFields.AgeGroupYears} years"),
                largerIsOlder: true),
            new NumberField<AttendanceRow>(EmployeeFields.ServiceArgument, "masa kerja", ["lama kerja", "lama bekerja", "masa bakti", "service"],
                (row, context) => Years(row.Employee?.JoinDate, context), "tahun", firstGroup: 0,
                explain: context => string.Create(CultureInfo.InvariantCulture, $"whole years since the join date, on {context.Today:yyyy-MM-dd}"),
                largerIsOlder: true),
        ];
        Conditions =
        [
            .. AttendanceCatalogParts.StatusConditions(StatusField),
            new Condition<AttendanceRow>("terlambat", ["telat", "late", "keterlambatan"], late, "ya"),
            new Condition<AttendanceRow>("tanpa absen pulang", ["lupa absen pulang", "tidak absen pulang", "no clock out"], noClockOut, "ya"),
        ];
        Narrowing = [StatusField, late, noClockOut];
        Department = department;
        EmployeeDetails = [.. Fields.Where(field => EmployeeDetailArguments.Contains(field.Name))];
    }

    public override IReadOnlyList<Field<AttendanceRow>> Fields { get; }

    public override IReadOnlyList<Condition<AttendanceRow>> Conditions { get; }

    public override IReadOnlyCollection<string> AsksForAll => EmployeeFields.EveryEmployee;

    public override string Noun => "hari";

    public override (string Singular, string Plural) Items => ("attendance record", "attendance records");

    public override string Source => "the HR system";

    public override string ListNote => string.Create(CultureInfo.InvariantCulture, $" (terlambat = clocking in after {_lateAfter:HH:mm})");

    public override IComparer<AttendanceRow> DefaultOrder { get; } = Comparer<AttendanceRow>.Create((left, right) =>
        left.Record.Date.CompareTo(right.Record.Date) is var byDate and not 0
            ? byDate
            : string.CompareOrdinal(left.Record.EmployeeNumber, right.Record.EmployeeNumber));

    public override Field<AttendanceRow>? ItemField => EmployeeField;

    /// <summary>"Berapa orang": the different employees among the days (scenario C4).</summary>
    public override DistinctCount<AttendanceRow>? Distinct { get; } = new("karyawan", row => row.Record.EmployeeNumber, Who,
        ["jumlah karyawan", "berapa karyawan", "jumlah orang", "berapa orang", "jumlah pegawai", "karyawan", "orang", "pegawai", "employees"]);

    public override Field<AttendanceRow>? DefaultChartGroup => StatusField;

    public override bool FoldsPieSlices => true;

    // Each line names its employee already; a sentence naming every match only takes room.
    public override bool NamesEveryMatch => false;

    private TextField<AttendanceRow> EmployeeField { get; }

    private DateField<AttendanceRow> DateField { get; }

    private CategoryField<AttendanceRow> StatusField { get; }

    private Field<AttendanceRow> Department { get; }

    private IReadOnlyList<Field<AttendanceRow>> Narrowing { get; }

    private IReadOnlyList<Field<AttendanceRow>> EmployeeDetails { get; }

    /// <summary>The days of the period asked for, as a filter on tanggal: "tanggal from 2026-12-01 to 2026-12-31".</summary>
    public FilterText<AttendanceRow> Period(DateOnly first, DateOnly last) =>
        new(DateField, string.Create(CultureInfo.InvariantCulture, $"{first:yyyy-MM-dd} sampai {last:yyyy-MM-dd}"));

    /// <summary>True when the query filters, groups, sorts or works out by an employee's details (pendidikan, kota, umur …).</summary>
    public bool NeedsEmployees(QuerySpec<AttendanceRow> spec)
    {
        ArgumentNullException.ThrowIfNull(spec);
        return spec.Filters.Select(filter => filter.Field)
            .Concat(spec.GroupBy)
            .Append(spec.Sort?.Field)
            .Append(spec.Measure.Field)
            .Any(field => field is not null && EmployeeDetails.Contains(field));
    }

    public override string Name(AttendanceRow item)
    {
        ArgumentNullException.ThrowIfNull(item);
        return item.Record.EmployeeName;
    }

    public override string Identify(AttendanceRow item)
    {
        ArgumentNullException.ThrowIfNull(item);
        return string.Create(CultureInfo.InvariantCulture, $"{Who(item)} {item.Record.Date:yyyy-MM-dd}");
    }

    /// <summary>"2026-12-02: Budi Santoso (K-001, Produksi) Hadir, terlambat; masuk 08:25, pulang 17:20".</summary>
    public override string Line(AttendanceRow item, QueryContext context)
    {
        ArgumentNullException.ThrowIfNull(item);

        var record = item.Record;
        var marks = string.Concat(
            IsLate(record) == true ? ", terlambat" : string.Empty,
            HasNoClockOut(record) == true ? ", tanpa absen pulang" : string.Empty);
        var times = record.Status == AttendanceStatus.Present || record.ClockIn is not null
            ? $"; {(record.ClockIn is { } clockIn ? $"masuk {Time(clockIn)}" : $"jam masuk {NotRecorded}")}, " +
              $"{(record.ClockOut is { } clockOut ? $"pulang {Time(clockOut)}" : $"jam pulang {NotRecorded}")}"
            : string.Empty;
        return string.Create(CultureInfo.InvariantCulture,
            $"{record.Date:yyyy-MM-dd}: {record.EmployeeName} ({record.EmployeeNumber}, {record.Department}) {AttendanceCatalogParts.Label(record.Status)}{marks}{times}");
    }

    /// <summary>
    /// The query as attendance answers it: <see cref="AttendanceCatalogParts.ChartRules"/>, and per date of a kind of
    /// day ("berapa orang tidak hadir tiap hari", scenario C4) the different employees, named.
    /// </summary>
    public override QuerySpec<AttendanceRow> Adjust(QuerySpec<AttendanceRow> spec)
    {
        ArgumentNullException.ThrowIfNull(spec);

        var adjusted = AttendanceCatalogParts.ChartRules(spec, StatusField, Department, Conditions[0], Narrowing);
        return adjusted.GroupBy is [var per] && per == DateField && adjusted.Measure.Kind == MeasureKind.Count
               && adjusted.Filters.Any(filter => Narrowing.Contains(filter.Field))
            ? adjusted with { Measure = new Measure<AttendanceRow>(MeasureKind.Distinct, null) }
            : adjusted;
    }

    /// <summary>
    /// "hadir 14; terlambat 2 (2026-12-02 08:25, 2026-12-09 08:12); tanpa absen pulang 0; sakit 0; cuti 0": per employee
    /// the dates, per date the employees, otherwise both. Per status the members are named instead.
    /// </summary>
    public override string? GroupDetail(Field<AttendanceRow> groupedBy, IReadOnlyList<AttendanceRow> members, QueryContext context)
    {
        ArgumentNullException.ThrowIfNull(members);
        if (groupedBy == StatusField)
        {
            return null;
        }

        string Which(AttendanceRow row) =>
            groupedBy == EmployeeField ? row.Record.Date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)
            : groupedBy == DateField ? Who(row)
            : Identify(row);

        string Listed(string label, Func<AttendanceRow, bool> counted, Func<AttendanceRow, string> written)
        {
            var days = members.Where(counted).ToList();
            var list = days.Count is > 0 and <= MaxListed ? $" ({string.Join(", ", days.Select(written))})" : string.Empty;
            return string.Create(CultureInfo.InvariantCulture, $"{label} {days.Count}{list}");
        }

        return string.Join("; ",
            string.Create(CultureInfo.InvariantCulture, $"hadir {members.Count(row => row.Record.Status == AttendanceStatus.Present)}"),
            Listed("terlambat", row => IsLate(row.Record) == true, row => $"{Which(row)} {Time(row.Record.ClockIn!.Value)}"),
            Listed("tanpa absen pulang", row => HasNoClockOut(row.Record) == true, Which),
            Listed("sakit", row => row.Record.Status == AttendanceStatus.Sick, Which),
            Listed("cuti", row => row.Record.Status == AttendanceStatus.Leave, Which));
    }

    private static string Who(AttendanceRow row) => $"{row.Record.EmployeeName} ({row.Record.EmployeeNumber})";

    /// <summary>Clocked in after <see cref="AttendanceOptions.LateAfter"/> on a day present; null on other days.</summary>
    private bool? IsLate(AttendanceRecord record) =>
        record is { Status: AttendanceStatus.Present, ClockIn: { } clockIn } ? clockIn > _lateAfter : null;

    private int? MinutesLate(AttendanceRecord record) =>
        IsLate(record) == true ? (int)(record.ClockIn!.Value - _lateAfter).TotalMinutes : null;

    /// <summary>Present without a clock-out; null on other days. Today is never fetched, so the day is over.</summary>
    private static bool? HasNoClockOut(AttendanceRecord record) =>
        record.Status == AttendanceStatus.Present ? record.ClockOut is null : null;

    /// <summary>A time of day in whole minutes since midnight: averaged, compared and written as "07:58".</summary>
    private static NumberField<AttendanceRow> Clock(string name, string label, IReadOnlyList<string> synonyms, Func<AttendanceRow, TimeOnly?> time) =>
        new(name, label, synonyms, (row, _) => time(row) is { } at ? (int)at.ToTimeSpan().TotalMinutes : null, string.Empty,
            format: minutes => Time(TimeOnly.FromTimeSpan(TimeSpan.FromMinutes(Math.Round(minutes, MidpointRounding.AwayFromZero)))),
            read: InMinutes, expected: "a time or a comparison such as >08:00, <07:30 or 07:00-08:00", canGroup: false);

    private static string Time(TimeOnly time) => time.ToString("HH:mm", CultureInfo.InvariantCulture);

    /// <summary>"&gt;08:10" as "&gt;490": every time of day (or hour alone) as whole minutes since midnight.</summary>
    private static string InMinutes(string text) =>
        ClockTime().Replace(text, match => (int.Parse(match.Groups["h"].Value, CultureInfo.InvariantCulture) * 60
            + (match.Groups["m"].Success ? int.Parse(match.Groups["m"].Value, CultureInfo.InvariantCulture) : 0)).ToString(CultureInfo.InvariantCulture));

    /// <summary>The calendar week, Monday to Sunday: "2026-12-14 s/d 2026-12-20".</summary>
    private static string Week(DateOnly date)
    {
        var monday = date.AddDays(-(((int)date.DayOfWeek + 6) % 7));
        return string.Create(CultureInfo.InvariantCulture, $"{monday:yyyy-MM-dd} s/d {monday.AddDays(6):yyyy-MM-dd}");
    }

    private static int? Years(DateOnly? start, QueryContext context) => WholeYears.Since(start, context.Today);

    [GeneratedRegex(@"(?<!\d)(?<h>[01]?\d|2[0-3])(?:[:.](?<m>[0-5]\d))?(?!\d)")]
    private static partial Regex ClockTime();
}
