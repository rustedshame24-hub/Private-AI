using PrivateAI.Sources.Snapshots;

namespace PrivateAI.Sources.Connectors.Rest;

/// <summary>
/// Where a question about a period gets its rows. Short periods: the rows of whole months, one call per month and kept for the
/// day, joined with the other list when the question needs it. Long ones: the system's own counts, as a year of rows is too
/// much to fetch for one question.
/// </summary>
/// <remarks>Months that have not begun are not asked for. The months of one question are fetched together.</remarks>
internal sealed class RestPeriodRows(RestConnectorDefinition definition, RestConnection system, TimeProvider clock)
{
    private readonly RestCatalog _catalog = definition.Catalog;

    private RestPeriod Period => definition.Data[_catalog.Data].Period!;

    /// <summary>Which data a period is answered from, by the calendar months it touches.</summary>
    public PeriodSource SourceOf(DateOnly first, DateOnly last)
    {
        var months = CountOfMonths(first, last);
        return months > _catalog.Period!.MaxMonths ? PeriodSource.TooLong
            : _catalog.Rollup is { } rollup && months >= rollup.FromMonths ? PeriodSource.Counts
            : PeriodSource.Rows;
    }

    /// <summary>The rows from <paramref name="first"/> to <paramref name="last"/>.</summary>
    /// <param name="withJoined">Whether to join each with its row of the other list.</param>
    /// <exception cref="RemoteToolServerException">The system failed, and there is no earlier copy.</exception>
    public async Task<PeriodRows> RowsAsync(DateOnly first, DateOnly last, bool withJoined, CancellationToken cancellationToken)
    {
        var today = Today;
        var months = Months(first, last);
        var begun = months.Where(month => month <= today).ToList();
        var copies = await Task.WhenAll(begun.Select(month => system.MonthAsync(_catalog.Data, month, cancellationToken)));
        var rows = copies.SelectMany(Complete).Where(row => row.Date(Period.Column) is { } day && day >= first && day <= last).ToList();
        IReadOnlyList<Snapshot<RestRow>> used = copies;
        if (withJoined && _catalog.Join is { } join)
        {
            var other = await system.RowsAsync(join.Data, cancellationToken);
            var byKey = other.Items.Where(row => row.HasValue(join.On))
                .GroupBy(row => row.Text(join.On)!, StringComparer.Ordinal)
                .ToDictionary(group => group.Key, group => group.First(), StringComparer.Ordinal);
            rows = [.. rows.Select(row => row.With(row.Text(join.On) is { } key ? byKey.GetValueOrDefault(key) : null))];
            used = [.. copies, other];
        }

        var fetched = begun.Zip(copies).ToDictionary(pair => pair.First, pair => pair.Second);
        return new PeriodRows(rows, DataAsOf(used), Period.SkipsFetchDay ? DataThrough(last, months, fetched, today) : null);
    }

    /// <summary>The system's counts for every whole month from <paramref name="first"/>'s to <paramref name="last"/>'s.</summary>
    /// <exception cref="RemoteToolServerException">The system failed, and there is no earlier copy.</exception>
    public async Task<PeriodRows> CountsAsync(DateOnly first, DateOnly last, CancellationToken cancellationToken)
    {
        var today = Today;
        var copies = await Task.WhenAll(Months(first, last)
            .Where(month => month <= today)
            .Select(month => system.MonthAsync(_catalog.Rollup!.Catalog.Data, month, cancellationToken)));
        return new PeriodRows([.. copies.SelectMany(copy => copy.Items)], DataAsOf(copies), DataThrough: null);
    }

    /// <summary>How many calendar months a period touches.</summary>
    public static int CountOfMonths(DateOnly first, DateOnly last) => (last.Year * 12) + last.Month - ((first.Year * 12) + first.Month) + 1;

    private DateOnly Today => DateOnly.FromDateTime(clock.GetLocalNow().DateTime);

    /// <summary>A month's rows without those of the day it was fetched on and later, when that day is not over.</summary>
    private IEnumerable<RestRow> Complete(Snapshot<RestRow> month) => Period.SkipsFetchDay
        ? month.Items.Where(row => row.Date(Period.Column) < LocalDay(month.FetchedAt))
        : month.Items;

    /// <summary>
    /// The last complete day, when the period goes past it: the day before a month was fetched, or yesterday for a month not
    /// asked for because it has not begun. Null when every day of the period is complete.
    /// </summary>
    private DateOnly? DataThrough(DateOnly last, List<DateOnly> months, Dictionary<DateOnly, Snapshot<RestRow>> fetched, DateOnly today)
    {
        DateOnly? through = null;
        foreach (var month in months)
        {
            var complete = fetched.TryGetValue(month, out var copy) ? LocalDay(copy.FetchedAt).AddDays(-1) : today.AddDays(-1);
            var needed = RestConnection.LastDay(month) < last ? RestConnection.LastDay(month) : last;
            if (complete < needed && (through is null || complete < through))
            {
                through = complete;
            }
        }

        return through;
    }

    /// <summary>The day of the oldest copy that was used because the system could not be asked; null when every copy is today's.</summary>
    private DateOnly? DataAsOf(IEnumerable<Snapshot<RestRow>> copies) =>
        copies.Where(copy => copy.IsStale).Select(copy => (DateOnly?)LocalDay(copy.FetchedAt)).Min();

    /// <summary>The first day of every calendar month from <paramref name="first"/>'s to <paramref name="last"/>'s.</summary>
    private static List<DateOnly> Months(DateOnly first, DateOnly last) =>
        [.. Enumerable.Range(0, CountOfMonths(first, last)).Select(new DateOnly(first.Year, first.Month, 1).AddMonths)];

    private DateOnly LocalDay(DateTimeOffset moment) => DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(moment, clock.LocalTimeZone).DateTime);
}

/// <summary>Which data a period is answered from.</summary>
public enum PeriodSource
{
    /// <summary>The rows: every detail can be asked.</summary>
    Rows,

    /// <summary>The system's own counts, and only what they are counted by.</summary>
    Counts,

    /// <summary>More months than one question may cover.</summary>
    TooLong,
}

/// <summary>The rows, or the counts, of a period.</summary>
/// <param name="DataAsOf">The day of an earlier copy that was used because the system could not be asked; null when all is from today.</param>
/// <param name="DataThrough">The last complete day, when the period goes past it; null when every day of the period is complete.</param>
internal sealed record PeriodRows(IReadOnlyList<RestRow> Rows, DateOnly? DataAsOf, DateOnly? DataThrough);
