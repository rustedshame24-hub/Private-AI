using System.Globalization;
using System.Text.RegularExpressions;

namespace PrivateAI.Sources.Querying;

/// <summary>
/// A period as the user wrote it, worked out from today by the code: "hari ini", "minggu depan", "bulan ini",
/// "Desember", "Januari 2027", "7 Desember 2026", "1 sampai 5 Desember 2026", "Oktober sampai Desember 2026", "tahun depan",
/// "2027", "2026-12-18", or "2026-12-01 sampai 2026-12-31". The model passes the words on; measured, small models get relative dates wrong more often than they copy words.
/// </summary>
internal static partial class PeriodReader
{
    private static readonly Dictionary<string, int> Months = new(StringComparer.OrdinalIgnoreCase)
    {
        ["januari"] = 1, ["jan"] = 1, ["january"] = 1,
        ["februari"] = 2, ["feb"] = 2, ["february"] = 2, ["pebruari"] = 2,
        ["maret"] = 3, ["mar"] = 3, ["march"] = 3,
        ["april"] = 4, ["apr"] = 4,
        ["mei"] = 5, ["may"] = 5,
        ["juni"] = 6, ["jun"] = 6, ["june"] = 6,
        ["juli"] = 7, ["jul"] = 7, ["july"] = 7,
        ["agustus"] = 8, ["agu"] = 8, ["agt"] = 8, ["august"] = 8, ["aug"] = 8,
        ["september"] = 9, ["sep"] = 9, ["sept"] = 9,
        ["oktober"] = 10, ["okt"] = 10, ["october"] = 10, ["oct"] = 10,
        ["november"] = 11, ["nov"] = 11, ["nopember"] = 11,
        ["desember"] = 12, ["des"] = 12, ["december"] = 12, ["dec"] = 12,
    };

    /// <summary>Whether the word is the name of a month, also a short one ("des").</summary>
    public static bool IsMonth(string word) => Months.ContainsKey(word);

    /// <summary>Which month the word names, 1 to 12; null when it names none.</summary>
    public static int? MonthOf(string word) => Months.TryGetValue(word, out var month) ? month : null;

    /// <summary>Whether the word is a date written as yyyy-MM-dd.</summary>
    public static bool IsDate(string word) => WholeIsoDate().IsMatch(word);

    /// <summary>The first and last day of the period, or null when the text names none.</summary>
    /// <param name="past">
    /// True when the period has been (days that were recorded): a month without a year is its last occurrence, "Januari" asked in
    /// December is the January before. False for what is still to come (birthdays): its next occurrence.
    /// </param>
    public static (DateOnly First, DateOnly Last)? Read(string text, DateOnly today, bool past = false)
    {
        ArgumentNullException.ThrowIfNull(text);
        var words = QueryText.Words(text);
        var monday = today.AddDays(-(((int)today.DayOfWeek + 6) % 7));
        var firstOfMonth = new DateOnly(today.Year, today.Month, 1);
        var firstOfYear = new DateOnly(today.Year, 1, 1);

        switch (words)
        {
            case "hari ini" or "today" or "sekarang":
                return (today, today);
            case "besok" or "tomorrow":
                return (today.AddDays(1), today.AddDays(1));
            case "lusa":
                return (today.AddDays(2), today.AddDays(2));
            case "kemarin" or "yesterday":
                return (today.AddDays(-1), today.AddDays(-1));
            case "minggu ini" or "pekan ini" or "this week":
                return (monday, monday.AddDays(6));
            case "minggu depan" or "pekan depan" or "minggu berikutnya" or "next week":
                return (monday.AddDays(7), monday.AddDays(13));
            case "minggu lalu" or "pekan lalu" or "minggu kemarin" or "last week":
                return (monday.AddDays(-7), monday.AddDays(-1));
            case "bulan ini" or "this month":
                return (firstOfMonth, firstOfMonth.AddMonths(1).AddDays(-1));
            case "bulan depan" or "bulan berikutnya" or "next month":
                return (firstOfMonth.AddMonths(1), firstOfMonth.AddMonths(2).AddDays(-1));
            case "bulan lalu" or "bulan kemarin" or "last month":
                return (firstOfMonth.AddMonths(-1), firstOfMonth.AddDays(-1));
            case "tahun ini" or "this year":
                return (firstOfYear, firstOfYear.AddYears(1).AddDays(-1));
            case "tahun depan" or "next year":
                return (firstOfYear.AddYears(1), firstOfYear.AddYears(2).AddDays(-1));
            case "tahun lalu" or "last year":
                return (firstOfYear.AddYears(-1), firstOfYear.AddDays(-1));
        }

        if (FromTo().Match(words) is { Success: true } range && ReadRange(range, today, past) is { } read)
        {
            return read;
        }

        var dates = IsoDate().Matches(words)
            .Select(match => DateOnly.TryParseExact(match.Value, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var date) ? date : (DateOnly?)null)
            .ToList();
        if (dates.Count is 1 or 2 && dates.All(date => date is not null))
        {
            var (first, last) = (dates[0]!.Value, dates[^1]!.Value);
            return first <= last ? (first, last) : (last, first);
        }

        if (MonthAndYear().Match(words) is { Success: true } named && FirstOfMonth(named, today, past) is { } firstOfNamed)
        {
            return (firstOfNamed, firstOfNamed.AddMonths(1).AddDays(-1));
        }

        if (DaysOfMonth().Match(words) is { Success: true } days && FirstOfMonth(days, today, past) is { } monthOfDays)
        {
            var from = Number(days.Groups["from"]);
            var to = days.Groups["to"].Success ? Number(days.Groups["to"]) : from;
            var last = DateTime.DaysInMonth(monthOfDays.Year, monthOfDays.Month);
            return from >= 1 && from <= to && to <= last ? (monthOfDays.AddDays(from - 1), monthOfDays.AddDays(to - 1)) : null;
        }

        if (YearOnly().Match(words) is { Success: true } wholeYear)
        {
            var first = new DateOnly(int.Parse(wholeYear.Groups["year"].Value, CultureInfo.InvariantCulture), 1, 1);
            return (first, first.AddYears(1).AddDays(-1));
        }

        return null;
    }

    /// <summary>
    /// From the first day of one period to the last day of another: "Oktober sampai Desember 2026". A month without a year is the
    /// last one before the end: "November sampai Januari 2027". Null when either is no period, or they are the wrong way round.
    /// </summary>
    private static (DateOnly First, DateOnly Last)? ReadRange(Match range, DateOnly today, bool past)
    {
        var start = range.Groups["first"].Value;
        return Read(range.Groups["last"].Value, today, past) is { } end
               && Read(start, start.Split(' ').Any(IsMonth) ? end.Last : today, past: true) is { } begin
               && begin.First <= end.Last
            ? (begin.First, end.Last)
            : null;
    }

    /// <summary>
    /// The first day of the month a match names. Without a year, the month's next occurrence ("Januari" asked in December is
    /// next January), or its last.
    /// </summary>
    private static DateOnly? FirstOfMonth(Match match, DateOnly today, bool past)
    {
        if (!Months.TryGetValue(match.Groups["month"].Value, out var month))
        {
            return null;
        }

        var year = match.Groups["year"].Success ? Number(match.Groups["year"])
            : past ? (month <= today.Month ? today.Year : today.Year - 1)
            : month >= today.Month ? today.Year : today.Year + 1;
        return new DateOnly(year, month, 1);
    }

    private static int Number(Group digits) => int.Parse(digits.Value, CultureInfo.InvariantCulture);

    [GeneratedRegex(@"^\d{4}-\d{2}-\d{2}$")]
    private static partial Regex WholeIsoDate();

    // "7 desember 2026", "tanggal 1 sampai 5 desember".
    [GeneratedRegex(@"^(?:dari\s+)?(?:tanggal\s+|tgl\s+)?(?<from>\d{1,2})(?:\s*(?:sampai(?:\s+dengan)?|hingga|s/d|-|to)\s*(?:tanggal\s+|tgl\s+)?(?<to>\d{1,2}))?\s+(?<month>[a-z]+)(?:\s+(?<year>(?:19|20)\d{2}))?$")]
    private static partial Regex DaysOfMonth();

    // "oktober sampai desember 2026", "1 desember - 5 januari 2027".
    [GeneratedRegex(@"^(?:dari\s+|from\s+)?(?<first>.+?)\s+(?:sampai(?:\s+dengan)?|hingga|s/d|-|–|to)\s+(?<last>.+)$")]
    private static partial Regex FromTo();

    [GeneratedRegex(@"\d{4}-\d{2}-\d{2}")]
    private static partial Regex IsoDate();

    [GeneratedRegex(@"^(?:bulan\s+)?(?<month>[a-z]+)(?:\s+(?<year>(?:19|20)\d{2}))?$")]
    private static partial Regex MonthAndYear();

    [GeneratedRegex(@"^(?:tahun\s+)?(?<year>(?:19|20)\d{2})$")]
    private static partial Regex YearOnly();
}
