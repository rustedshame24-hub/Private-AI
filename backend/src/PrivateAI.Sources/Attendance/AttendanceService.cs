using System.Globalization;
using PrivateAI.SharedKernel.Chat;
using PrivateAI.Sources.Connectors;
using PrivateAI.Sources.Snapshots;

namespace PrivateAI.Sources.Attendance;

/// <summary>
/// Where every attendance question gets its data. Up to <see cref="AttendanceOptions.SummaryFromMonths"/> − 1 calendar
/// months: every employee's days, one HR call per whole month kept for the day (key "attendance:yyyy-MM"), joined with
/// the employees' details by employee number when the question needs them. Longer periods, up to
/// <see cref="AttendanceOptions.MaxRangeMonths"/>: the HR system's own days per month, department and status (key
/// "attendance-summary:yyyy-MM"), as a year of every employee's days is too much to fetch for one question.
/// </summary>
/// <remarks>
/// Days from the day a month was fetched onward are left out: that day is not over, so its records are not complete.
/// Months that have not begun are not asked for. The months of one question are fetched together.
/// </remarks>
public sealed class AttendanceService(
    IAttendanceFeed feed, IEmployeeFeed employees, SnapshotCache cache, AttendanceOptions options, IConnectorCallLog calls, TimeProvider timeProvider)
{
    /// <summary>The start of the keys of the months of every employee's days in the cache.</summary>
    public const string RowsKeyPrefix = "attendance:";

    /// <summary>The start of the keys of the months of the HR system's counts in the cache.</summary>
    public const string SummaryKeyPrefix = "attendance-summary:";

    /// <summary>The key of the employees in the cache.</summary>
    public const string EmployeesKey = "attendance-employees";

    private const string MonthFormat = "yyyy-MM";

    // How the log names the HR system's lists.
    private const string DaysList = "attendance";
    private const string SummaryList = "attendance-summary";
    private const string EmployeesList = "employees";
    private const string ReachedBy = "rest";

    /// <summary>Today in the server's time zone; relative dates and incomplete days are worked out from it.</summary>
    internal DateOnly Today => DateOnly.FromDateTime(timeProvider.GetLocalNow().DateTime);

    /// <summary>Which data a period is answered from, by the calendar months it touches.</summary>
    internal AttendancePeriodKind Kind(DateOnly first, DateOnly last)
    {
        var months = Months(first, last).Count;
        return months > options.MaxRangeMonths ? AttendancePeriodKind.TooLong
            : months >= options.SummaryFromMonths ? AttendancePeriodKind.Summary
            : AttendancePeriodKind.Rows;
    }

    /// <summary>Every employee's days from <paramref name="first"/> to <paramref name="last"/>, by date then employee number.</summary>
    /// <param name="withEmployees">Join each day with the employee's details (only when the question filters or counts by them).</param>
    /// <exception cref="AttendanceSourceException">The HR system failed and there is no earlier copy.</exception>
    internal async Task<AttendanceRows> RowsAsync(DateOnly first, DateOnly last, bool withEmployees, CancellationToken cancellationToken)
    {
        var today = Today;
        var months = Months(first, last);
        var begun = months.Where(month => month <= today).ToList();
        var snapshots = await Task.WhenAll(begun.Select(month => cache.GetAsync(
            Key(RowsKeyPrefix, month), token => AskAsync(DaysList, month, () => feed.FetchAsync(month, LastDay(month), token)), cancellationToken)));

        var details = withEmployees ? await cache.GetAsync(
            EmployeesKey, token => AskAsync(EmployeesList, month: null, () => employees.FetchAllAsync(token)), cancellationToken) : null;
        var byNumber = details?.Items.GroupBy(employee => employee.EmployeeNumber, StringComparer.Ordinal)
            .ToDictionary(group => group.Key, group => group.First(), StringComparer.Ordinal);

        var rows = snapshots
            .SelectMany(snapshot => snapshot.Items.Where(record => record.Date < LocalDay(snapshot.FetchedAt)))
            .Where(record => record.Date >= first && record.Date <= last)
            .OrderBy(record => record.Date)
            .ThenBy(record => record.EmployeeNumber, StringComparer.Ordinal)
            .Select(record => new AttendanceRow(record, byNumber?.GetValueOrDefault(record.EmployeeNumber)))
            .ToList();

        List<(DateTimeOffset, bool)> copies = [.. snapshots.Select(Copy)];
        if (details is not null)
        {
            copies.Add(Copy(details));
        }

        var fetched = begun.Zip(snapshots).ToDictionary(pair => pair.First, pair => pair.Second);
        return new AttendanceRows(rows, DataAsOf(copies), DataThrough(last, months, fetched, today));
    }

    /// <summary>
    /// The HR system's days per month, department and status for every whole month from <paramref name="first"/>'s to
    /// <paramref name="last"/>'s, in month order.
    /// </summary>
    /// <exception cref="AttendanceSourceException">The HR system failed and there is no earlier copy.</exception>
    internal async Task<AttendanceSummary> SummaryAsync(DateOnly first, DateOnly last, CancellationToken cancellationToken)
    {
        var all = Months(first, last);
        var months = all.Where(month => month <= Today).ToList();
        var snapshots = await Task.WhenAll(months.Select(month => cache.GetAsync(
            Key(SummaryKeyPrefix, month), token => AskAsync(SummaryList, month, () => feed.FetchSummaryAsync(month, LastDay(month), token)), cancellationToken)));

        var rows = snapshots.SelectMany(snapshot => snapshot.Items).OrderBy(row => row.Month).ToList();
        return new AttendanceSummary(rows, all[0], all[^1], DataAsOf(snapshots.Select(Copy)));
    }

    private Task<IReadOnlyList<T>> AskAsync<T>(string list, DateOnly? month, Func<Task<IReadOnlyList<T>>> ask) => calls.MakeAsync(
        new ConnectorCall(BuiltInSources.Attendance.Value, ReachedBy, list) { Period = month is { } first ? (first, LastDay(first)) : null },
        timeProvider,
        ask,
        (call, rows) => call with { RowCount = rows.Count });

    /// <summary>
    /// The last complete day, when the period goes past it: the day before a month was fetched, or yesterday for a month
    /// not asked for because it has not begun. Null when every day of the period is complete.
    /// </summary>
    private DateOnly? DataThrough(
        DateOnly last, List<DateOnly> months, Dictionary<DateOnly, Snapshot<AttendanceRecord>> fetched, DateOnly today)
    {
        DateOnly? through = null;
        foreach (var month in months)
        {
            var complete = fetched.TryGetValue(month, out var snapshot) ? LocalDay(snapshot.FetchedAt).AddDays(-1) : today.AddDays(-1);
            var needed = LastDay(month) < last ? LastDay(month) : last;
            if (complete < needed && (through is null || complete < through))
            {
                through = complete;
            }
        }

        return through;
    }

    /// <summary>The earliest day of an earlier copy used because its source could not be asked; null when every copy is today's.</summary>
    private DateOnly? DataAsOf(IEnumerable<(DateTimeOffset FetchedAt, bool IsStale)> copies) =>
        copies.Where(copy => copy.IsStale).Select(copy => (DateOnly?)LocalDay(copy.FetchedAt)).Min();

    private static (DateTimeOffset FetchedAt, bool IsStale) Copy<T>(Snapshot<T> snapshot) => (snapshot.FetchedAt, snapshot.IsStale);

    /// <summary>The first day of every calendar month from <paramref name="first"/>'s to <paramref name="last"/>'s.</summary>
    private static List<DateOnly> Months(DateOnly first, DateOnly last)
    {
        var months = new List<DateOnly>();
        for (var month = new DateOnly(first.Year, first.Month, 1); month <= last; month = month.AddMonths(1))
        {
            months.Add(month);
        }

        return months;
    }

    private static DateOnly LastDay(DateOnly month) => month.AddMonths(1).AddDays(-1);

    private static string Key(string prefix, DateOnly month) => prefix + month.ToString(MonthFormat, CultureInfo.InvariantCulture);

    private DateOnly LocalDay(DateTimeOffset moment) => DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(moment, timeProvider.LocalTimeZone).DateTime);
}

/// <summary>Which data a period is answered from.</summary>
public enum AttendancePeriodKind
{
    /// <summary>Every employee's days: every detail can be asked.</summary>
    Rows,

    /// <summary>The HR system's days per month, department and status only.</summary>
    Summary,

    /// <summary>More months than one question may cover.</summary>
    TooLong,
}

/// <summary>One employee's day, with their details from the HR system when the question needs them.</summary>
/// <param name="Employee">Null when not asked for, or when the HR system has no employee with this number.</param>
internal sealed record AttendanceRow(AttendanceRecord Record, Employee? Employee);

/// <summary>Every employee's days of a period.</summary>
/// <param name="DataAsOf">The day of an earlier copy that was used because the HR system could not be asked; null when all is from today.</param>
/// <param name="DataThrough">The last complete day, when the period goes past it; null when every day of the period is complete.</param>
internal sealed record AttendanceRows(IReadOnlyList<AttendanceRow> Rows, DateOnly? DataAsOf, DateOnly? DataThrough);

/// <summary>The HR system's days per month, department and status over whole months.</summary>
/// <param name="FirstMonth">The first month counted, as its first day.</param>
/// <param name="LastMonth">The last month counted, as its first day.</param>
/// <param name="DataAsOf">The day of an earlier copy that was used because the HR system could not be asked; null when all is from today.</param>
internal sealed record AttendanceSummary(IReadOnlyList<AttendanceSummaryRow> Rows, DateOnly FirstMonth, DateOnly LastMonth, DateOnly? DataAsOf);
