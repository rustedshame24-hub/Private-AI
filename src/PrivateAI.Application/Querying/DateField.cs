using System.Globalization;
using System.Text.RegularExpressions;

namespace PrivateAI.Application.Querying;

/// <summary>A date as recorded (tanggal lahir, tanggal masuk): a filter is a period ("2020", "Maret 2021", "yyyy-MM-dd sampai yyyy-MM-dd") or "kosong".</summary>
/// <param name="canGroup">True to count per day ("2026-12-03"), only the days in the data; false where one date is one item (a birth date).</param>
internal sealed class DateField<T>(string name, string label, IReadOnlyList<string> synonyms, Func<T, DateOnly?> value, bool canGroup = false)
    : Field<T>(name, label, synonyms)
{
    public override bool CanGroup => canGroup;

    public DateOnly? ValueOf(T item) => value(item);

    public override FieldFilter<T> Filter(string text, IReadOnlyList<T> items, QueryContext context)
    {
        var (asked, negated) = QueryText.WithoutNot(text);
        if (QueryText.AsksForEmpty(asked))
        {
            return negated
                ? new FieldFilter<T>(item => value(item) is not null, $"{Label} recorded")
                : new FieldFilter<T>(item => value(item) is null, $"{Label} not recorded");
        }

        if (PeriodReader.Read(text, context.Today) is not { } period)
        {
            return FieldFilters.Invalid<T>(
                $"'{Name}' must be a period such as 2020, Maret 2021, bulan lalu, or yyyy-MM-dd sampai yyyy-MM-dd; or kosong (got '{text}').");
        }

        return new FieldFilter<T>(
            item => value(item) is { } date && date >= period.First && date <= period.Last,
            $"{Label} {Periods.Describe(period, context.Today)}");
    }

    public override IComparable? SortKey(T item, QueryContext context) => value(item);

    public override string Direction(bool highFirst) => highFirst ? "latest first" : "earliest first";

    public override Buckets<T> Group(IReadOnlyList<T> items, QueryContext context)
    {
        if (!canGroup)
        {
            return base.Group(items, context);
        }

        var groups = items.Where(item => value(item) is not null)
            .GroupBy(item => value(item)!.Value)
            .OrderBy(group => group.Key)
            .Select(group => new Bucket<T>(group.Key.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture), [.. group]))
            .ToList();
        return new Buckets<T>(groups, [.. items.Where(item => value(item) is null)]);
    }
}

/// <summary>
/// The yearly return of a date (ulang tahun of the birth date, ulang tahun kerja of the join date): a filter is a period
/// of at most a year ("hari ini", "minggu depan", "bulan ini", "Januari"), optionally with which one ("ke-5", "genap 5
/// tahun"), and each item found says on which day and which one it is. The code works this out: small models compare
/// dates and count years unreliably.
/// </summary>
/// <param name="ordinal">How the n-th return is written, for example "ke-{0}" or "genap {0} tahun".</param>
internal sealed partial class AnniversaryField<T>(
    string name, string label, IReadOnlyList<string> synonyms, Func<T, DateOnly?> start, string ordinal)
    : Field<T>(name, label, synonyms)
{
    /// <summary>The longest period that can be asked for: a whole year, so every anniversary comes up once.</summary>
    public const int MaxDays = 366;

    public override FieldFilter<T> Filter(string text, IReadOnlyList<T> items, QueryContext context)
    {
        int? which = null;
        var rest = text;
        if (Ordinal().Match(text) is { Success: true } match)
        {
            which = int.Parse(match.Groups["n"].Value, CultureInfo.InvariantCulture);
            rest = text.Remove(match.Index, match.Length);
        }

        rest = rest.Trim(' ', ',', ';', '-');
        (DateOnly First, DateOnly Last)? period = rest.Length == 0 && which is not null
            ? (context.Today, context.Today.AddDays(MaxDays - 1))
            : PeriodReader.Read(rest, context.Today);
        if (period is not { } days)
        {
            return FieldFilters.Invalid<T>(
                $"'{Name}' must be a period such as hari ini, minggu ini, bulan depan, Januari, tahun depan, or yyyy-MM-dd sampai yyyy-MM-dd (got '{text}').");
        }

        if (days.Last.DayNumber - days.First.DayNumber + 1 > MaxDays)
        {
            return FieldFilters.Invalid<T>(
                string.Create(CultureInfo.InvariantCulture, $"'{Name}' can cover at most {MaxDays} days (got '{text}')."));
        }

        var description = $"{Label} {Periods.Describe(days, context.Today)}" +
                          (which is { } n ? $" ({string.Format(CultureInfo.InvariantCulture, ordinal, n)})" : string.Empty);
        return new FieldFilter<T>(item => In(item, days, which) is not null, description)
        {
            Annotate = item => In(item, days, which) is { } day
                ? string.Create(CultureInfo.InvariantCulture, $"{Label} {day:yyyy-MM-dd} ({string.Format(CultureInfo.InvariantCulture, ordinal, Years(item, day))})")
                : null,
            Order = item => In(item, days, which),
        };
    }

    /// <summary>The next return on or after today: who comes first.</summary>
    public override IComparable? SortKey(T item, QueryContext context) =>
        In(item, (context.Today, context.Today.AddDays(MaxDays - 1)), which: null);

    public override string Direction(bool highFirst) => highFirst ? "furthest first" : "soonest first";

    /// <summary>The first return in the period (the n-th, when asked); 29 February falls on 28 February in other years.</summary>
    private DateOnly? In(T item, (DateOnly First, DateOnly Last) period, int? which)
    {
        if (start(item) is not { } date)
        {
            return null;
        }

        for (var year = period.First.Year; year <= period.Last.Year; year++)
        {
            var day = date.AddYears(year - date.Year);
            if (day > date && day >= period.First && day <= period.Last && (which is null || year - date.Year == which))
            {
                return day;
            }
        }

        return null;
    }

    private int Years(T item, DateOnly day) => day.Year - start(item)!.Value.Year;

    // "ke-5", "ke 5", "genap 5", "5 tahun": which return, apart from the period.
    [GeneratedRegex(@"(?<![\d-])(?:ke-?\s*(?<n>\d{1,3})|genap\s+(?<n>\d{1,3})(?:\s*tahun)?|(?<n>\d{1,3})\s*tahun)(?![\d-])", RegexOptions.IgnoreCase)]
    private static partial Regex Ordinal();
}

/// <summary>How a period is written for the model.</summary>
internal static class Periods
{
    public static string Describe((DateOnly First, DateOnly Last) period, DateOnly today) =>
        period.First == period.Last
            ? period.First == today
                ? string.Create(CultureInfo.InvariantCulture, $"today ({today:yyyy-MM-dd})")
                : string.Create(CultureInfo.InvariantCulture, $"on {period.First:yyyy-MM-dd}")
            : string.Create(CultureInfo.InvariantCulture, $"from {period.First:yyyy-MM-dd} to {period.Last:yyyy-MM-dd}");
}
