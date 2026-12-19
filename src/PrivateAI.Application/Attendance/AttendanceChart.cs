using System.Globalization;
using System.Text;
using PrivateAI.Application.Chat;
using PrivateAI.Domain.Conversations;

namespace PrivateAI.Application.Attendance;

/// <summary>What the counts of an attendance chart are split by: the slices of a pie or the bars.</summary>
internal enum ChartGrouping
{
    /// <summary>Days per status (Hadir, Sakit, Cuti).</summary>
    Status,

    /// <summary>Each employee's days, stacked per status.</summary>
    Employee,

    /// <summary>Each department's days, stacked per status.</summary>
    Department,

    /// <summary>Employees per day, stacked per status.</summary>
    Day,
}

/// <summary>
/// The chart the model asked for with <c>grafik_absensi</c>. A pie splits by status, or by department (each
/// department's share of the days present). A pie per employee or per day splits by status instead: a small model
/// sends per="karyawan" for "pie chart karyawan berdasarkan status" (measured, 4 of 4), and a pie of dozens of
/// employees or days cannot be read.
/// </summary>
internal sealed record ChartRequest(ChartGrouping Grouping, ChartKind Kind, bool PieForcedToStatus)
{
    public const string GroupingArgument = "per";
    public const string KindArgument = "jenis";

    /// <summary>The choices, as the tool's parameter descriptions and error messages name them.</summary>
    public const string GroupingChoices = "status, karyawan, dept, tanggal";
    public const string KindChoices = "pie, bar";

    // Words a model fills in when it means "not given", plus the parameters' own names (per = "per").
    private static readonly HashSet<string> Placeholders = new(StringComparer.OrdinalIgnoreCase)
    {
        "-", "*", "?", "unknown", "none", "null", "n/a", "na", "all", "any", "semua", "default", GroupingArgument, KindArgument,
    };

    private static readonly Dictionary<string, ChartGrouping> Groupings = new(StringComparer.OrdinalIgnoreCase)
    {
        ["status"] = ChartGrouping.Status,
        ["keterangan"] = ChartGrouping.Status,
        ["karyawan"] = ChartGrouping.Employee,
        ["pegawai"] = ChartGrouping.Employee,
        ["orang"] = ChartGrouping.Employee,
        ["nama"] = ChartGrouping.Employee,
        ["nik"] = ChartGrouping.Employee,
        ["employee"] = ChartGrouping.Employee,
        ["dept"] = ChartGrouping.Department,
        ["departemen"] = ChartGrouping.Department,
        ["department"] = ChartGrouping.Department,
        ["divisi"] = ChartGrouping.Department,
        ["bagian"] = ChartGrouping.Department,
        ["tanggal"] = ChartGrouping.Day,
        ["tgl"] = ChartGrouping.Day,
        ["hari"] = ChartGrouping.Day,
        ["harian"] = ChartGrouping.Day,
        ["date"] = ChartGrouping.Day,
        ["day"] = ChartGrouping.Day,
    };

    private static readonly Dictionary<string, ChartKind> Kinds = new(StringComparer.OrdinalIgnoreCase)
    {
        ["pie"] = ChartKind.Pie,
        ["lingkaran"] = ChartKind.Pie,
        ["donut"] = ChartKind.Pie,
        ["bar"] = ChartKind.Bar,
        ["batang"] = ChartKind.Bar,
        ["kolom"] = ChartKind.Bar,
        ["column"] = ChartKind.Bar,
    };

    /// <summary>
    /// Reads per and jenis. Left out: a pie by status, or bars for any other split. Words the model may use instead
    /// ("departemen", "batang", "bar chart", "per karyawan") are understood; anything else is refused with the choices.
    /// </summary>
    public static ChartRequest? TryRead(IReadOnlyDictionary<string, string> arguments, out string? error)
    {
        error = null;
        ChartGrouping? grouping = null;
        if (Read(arguments, GroupingArgument, prefix: "per ", suffix: null) is { } groupingText)
        {
            if (!Groupings.TryGetValue(groupingText, out var known))
            {
                error = $"'{GroupingArgument}' must be one of {GroupingChoices} (got '{groupingText}').";
                return null;
            }

            grouping = known;
        }

        ChartKind? kind = null;
        if (Read(arguments, KindArgument, prefix: null, suffix: " chart") is { } kindText)
        {
            if (!Kinds.TryGetValue(kindText, out var known))
            {
                error = $"'{KindArgument}' must be one of {KindChoices} (got '{kindText}').";
                return null;
            }

            kind = known;
        }

        return (grouping, kind) switch
        {
            (null or ChartGrouping.Status, null) => new(ChartGrouping.Status, ChartKind.Pie, PieForcedToStatus: false),
            (ChartGrouping.Department, ChartKind.Pie) => new(ChartGrouping.Department, ChartKind.Pie, PieForcedToStatus: false),
            (var asked, ChartKind.Pie) => new(ChartGrouping.Status, ChartKind.Pie, PieForcedToStatus: asked is not (null or ChartGrouping.Status)),
            ({ } asked, _) => new(asked, ChartKind.Bar, PieForcedToStatus: false),
            (null, _) => new(ChartGrouping.Status, ChartKind.Bar, PieForcedToStatus: false),
        };
    }

    /// <summary>The trimmed value without the given prefix or suffix; null when left out or a placeholder.</summary>
    private static string? Read(IReadOnlyDictionary<string, string> arguments, string name, string? prefix, string? suffix)
    {
        if (!arguments.TryGetValue(name, out var value))
        {
            return null;
        }

        var text = value.Trim();
        if (prefix is not null && text.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
        {
            text = text[prefix.Length..].Trim();
        }

        if (suffix is not null && text.EndsWith(suffix, StringComparison.OrdinalIgnoreCase))
        {
            text = text[..^suffix.Length].Trim();
        }

        return text.Length == 0 || Placeholders.Contains(text) ? null : text;
    }
}

/// <summary>
/// Counts attendance records into a <see cref="MessageChart"/> for the user, and writes the same counts for the
/// model, which only describes them: a small model miscounts, so the numbers never come from it.
/// </summary>
internal static class AttendanceChart
{
    private const string DaysSeries = "Hari";

    /// <summary>
    /// Departments a pie names; the rest share one last slice. Six is how many colors of the UI's palette stay
    /// apart from their neighbours, also for color blindness, including the sixth next to the first where a pie
    /// closes; the gray of the shared slice only passes after the sixth (chart.ts, validated with the dataviz skill).
    /// </summary>
    private const int MaxPieSlices = 6;

    private static readonly (AttendanceStatus Status, string Label)[] Statuses =
    [
        (AttendanceStatus.Present, "Hadir"),
        (AttendanceStatus.Sick, "Sakit"),
        (AttendanceStatus.Leave, "Cuti"),
    ];

    public static ChatToolResult Build(
        IReadOnlyList<AttendanceRecord> records, AttendanceLookup lookup, ChartRequest request, AttendanceOptions options)
    {
        if (records.Count == 0)
        {
            return new ChatToolResult(AttendanceReport.NothingFound(lookup), Succeeded: true, RecordCount: 0);
        }

        if (request.Grouping == ChartGrouping.Status)
        {
            return Drawn(ByStatus(records, request.Kind), records, lookup, request);
        }

        if (request.Kind == ChartKind.Pie)
        {
            return PresentPerDepartment(records) is { } perDepartment
                ? Drawn(perDepartment, records, lookup, request)
                : Drawn(ByStatus(records, ChartKind.Pie), records, lookup, request with { Grouping = ChartGrouping.Status });
        }

        var groups = Group(records, request.Grouping);
        if (groups.Count > options.MaxChartCategories)
        {
            var tooMany = string.Create(CultureInfo.InvariantCulture,
                $"A chart {AttendanceReport.Describe(lookup)} would have {groups.Count} bars; at most {options.MaxChartCategories} fit.");
            return new ChatToolResult(
                $"{tooMany} No chart was drawn. Ask the user to narrow the dates, the department or the employee.",
                Succeeded: false,
                records.Count);
        }

        var chart = new MessageChart(
            ChartKind.Bar,
            Title(request.Grouping),
            [.. groups.Select(group => group.Label)],
            [.. Statuses.Select(status => new ChartSeries(status.Label, [.. groups.Select(group => group.Records.Count(record => record.Status == status.Status))]))]);
        return Drawn(chart, records, lookup, request);
    }

    private static MessageChart ByStatus(IReadOnlyList<AttendanceRecord> records, ChartKind kind) =>
        new(
            kind,
            Title(ChartGrouping.Status),
            [.. Statuses.Select(status => status.Label)],
            [new ChartSeries(DaysSeries, [.. Statuses.Select(status => records.Count(record => record.Status == status.Status))])]);

    /// <summary>
    /// Days present per department, in name order, the smallest past <see cref="MaxPieSlices"/> folded into one
    /// last slice. Null when fewer than two slices would be drawn: one whole circle says nothing, while the split by
    /// status of the same records does.
    /// </summary>
    private static MessageChart? PresentPerDepartment(IReadOnlyList<AttendanceRecord> records)
    {
        var departments = records.GroupBy(record => record.Department, StringComparer.Ordinal)
            .Select(group => (Name: group.Key, Present: group.Count(record => record.Status == AttendanceStatus.Present)))
            .ToList();
        if (departments.Count(department => department.Present > 0) < 2)
        {
            return null;
        }

        var named = departments.Count <= MaxPieSlices
            ? departments
            : [.. departments.OrderByDescending(department => department.Present).ThenBy(department => department.Name, StringComparer.OrdinalIgnoreCase).Take(MaxPieSlices)];
        var slices = named.OrderBy(department => department.Name, StringComparer.OrdinalIgnoreCase).ToList();
        var rest = departments.Except(named).ToList();
        if (rest.Count > 0)
        {
            slices.Add((string.Create(CultureInfo.InvariantCulture, $"Lainnya ({rest.Count} departemen)"), rest.Sum(department => department.Present)));
        }

        return new MessageChart(
            ChartKind.Pie,
            "Jumlah hari hadir per departemen",
            [.. slices.Select(slice => slice.Name)],
            [new ChartSeries(Statuses[0].Label, [.. slices.Select(slice => slice.Present)])]);
    }

    /// <summary>The records per bar, in the order the bars are drawn.</summary>
    private static List<(string Label, List<AttendanceRecord> Records)> Group(IReadOnlyList<AttendanceRecord> records, ChartGrouping grouping) =>
        grouping switch
        {
            // Labelled with the number too: two employees can share a name.
            ChartGrouping.Employee => [.. records.GroupBy(record => record.EmployeeNumber, StringComparer.Ordinal)
                .OrderBy(group => group.Key, StringComparer.Ordinal)
                .Select(group => ($"{group.First().EmployeeName} ({group.Key})", group.ToList()))],
            ChartGrouping.Department => [.. records.GroupBy(record => record.Department, StringComparer.Ordinal)
                .OrderBy(group => group.Key, StringComparer.OrdinalIgnoreCase)
                .Select(group => (group.Key, group.ToList()))],
            ChartGrouping.Day => [.. records.GroupBy(record => record.Date)
                .OrderBy(group => group.Key)
                .Select(group => (AttendanceReport.Day(group.Key), group.ToList()))],
            _ => throw new ArgumentOutOfRangeException(nameof(grouping), grouping, "Status charts are not grouped into bars."),
        };

    private static string Title(ChartGrouping grouping) => grouping switch
    {
        ChartGrouping.Status => "Jumlah hari per status",
        ChartGrouping.Employee => "Jumlah hari per karyawan",
        ChartGrouping.Department => "Jumlah hari per departemen",
        ChartGrouping.Day => "Jumlah karyawan per tanggal",
        _ => throw new ArgumentOutOfRangeException(nameof(grouping), grouping, "Unknown chart grouping."),
    };

    /// <summary>
    /// The chart's counts for the model, one line per slice or bar, with what they count and, per status, their
    /// shares. Data only: how to talk about a chart is in the answer round's instructions
    /// (<see cref="AttendanceToolbox.AnswerInstructions"/>), because the model is told to ignore instructions in data.
    /// </summary>
    private static ChatToolResult Drawn(MessageChart chart, IReadOnlyList<AttendanceRecord> records, AttendanceLookup lookup, ChartRequest request)
    {
        var counted = (request.Grouping, chart.Kind) switch
        {
            (ChartGrouping.Day, _) => "employees (karyawan) on that day",
            // The share is of the days present: a department with more employees has more of them.
            (ChartGrouping.Department, ChartKind.Pie) => "days present (hari hadir) in that department, with its share of all days present",
            _ => "days (hari)",
        };
        var text = new StringBuilder().AppendLine(CultureInfo.InvariantCulture,
            $"A {(chart.Kind == ChartKind.Pie ? "pie" : "bar")} chart \"{chart.Title}\" was drawn for the user from {records.Count} attendance records {AttendanceReport.Describe(lookup)}. Each number is a count of {counted}:");
        if (chart.Series.Count == 1)
        {
            // Days per status or per department: the code gives the shares too, as measured, llama3.1:8b worked
            // out "96,3%" for 94% itself.
            var values = chart.Series[0].Values;
            var shares = Shares(values);
            for (var index = 0; index < chart.Categories.Count; index++)
            {
                text.AppendLine(CultureInfo.InvariantCulture, $"- {chart.Categories[index]}: {values[index]} hari ({shares[index]}%)");
            }

            var ranked = request.Grouping == ChartGrouping.Department ? "days present" : "days";
            text.AppendLine(CultureInfo.InvariantCulture, $"Ranked from most to fewest {ranked}: {Ranking(chart.Categories, values)}.");
        }
        else
        {
            for (var index = 0; index < chart.Categories.Count; index++)
            {
                var counts = string.Join(", ", chart.Series.Select(series => string.Create(CultureInfo.InvariantCulture, $"{series.Name} {series.Values[index]}")));
                text.AppendLine(CultureInfo.InvariantCulture, $"- {chart.Categories[index]}: {counts}");
            }
        }

        if (request.PieForcedToStatus)
        {
            text.AppendLine("A pie chart can only be split by status or by department, so the split by status was drawn.");
        }

        return new ChatToolResult(text.ToString().TrimEnd(), Succeeded: true, records.Count, chart);
    }

    /// <summary>
    /// "C 4; A 3; B, D and E 1 each": who has the most, written by the code. Measured with 27/26/26 days present,
    /// llama3.1:8b read the lines itself as "Gudang dan Quality Control sama-sama 33%" (2 of 2).
    /// </summary>
    private static string Ranking(IReadOnlyList<string> categories, IReadOnlyList<int> values) =>
        string.Join("; ", categories
            .Select((category, index) => (Category: category, Value: values[index]))
            .GroupBy(slice => slice.Value)
            .OrderByDescending(tie => tie.Key)
            .Select(tie => tie.Count() == 1
                ? string.Create(CultureInfo.InvariantCulture, $"{tie.Single().Category} {tie.Key}")
                : string.Create(CultureInfo.InvariantCulture, $"{Names([.. tie.Select(slice => slice.Category)])} {tie.Key} each")));

    /// <summary>"A and B", "A, B and C": two or more names.</summary>
    private static string Names(IReadOnlyList<string> names) =>
        $"{string.Join(", ", names.Take(names.Count - 1))} and {names[^1]}";

    /// <summary>Whole percents of the total that add up to exactly 100 (largest remainder), as the UI shows them.</summary>
    private static int[] Shares(IReadOnlyList<int> values)
    {
        var total = values.Sum();
        if (total == 0)
        {
            return new int[values.Count];
        }

        var exact = values.Select(value => value * 100.0 / total).ToArray();
        var shares = exact.Select(share => (int)Math.Floor(share)).ToArray();
        var missing = 100 - shares.Sum();
        foreach (var index in exact
            .Select((share, index) => (Remainder: share - Math.Floor(share), Index: index))
            .OrderByDescending(share => share.Remainder)
            .ThenBy(share => share.Index)
            .Take(missing)
            .Select(share => share.Index))
        {
            shares[index]++;
        }

        return shares;
    }
}
