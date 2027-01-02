using System.Globalization;
using System.Text.RegularExpressions;
using PrivateAI.SharedKernel.Prompts;
using PrivateAI.Sources.Querying;

namespace PrivateAI.Sources.Connectors.Rest;

/// <summary>Turns a field of a connector file into the query engine's field that reads its column.</summary>
internal static partial class RestFields
{
    private const string DateFormat = "yyyy-MM-dd";
    private const string MonthFormat = "yyyy-MM";

    /// <param name="missing">Written for a value a row does not have.</param>
    public static Field<RestRow> Build(RestField field, string missing) => field switch
    {
        RestTextField text => BuildText(text, missing),
        RestCategoryField category => new CategoryField<RestRow>(
            category.Name, category.Label, category.Words, row => Of(category, row)?.Text(category.Column),
            [.. category.Ladder, .. category.KnownValues.Except(category.Ladder)], Cleaning(category.DropsPrefix), Aliases(category),
            ignores: value => category.EveryValue.Any(word => QueryText.Words(word) == QueryText.Words(value))),
        RestDateField date => new DateField<RestRow>(date.Name, date.Label, date.Words, row => Of(date, row)?.Date(date.Column), date.PerDay) { IsOverTime = true },
        RestYearsSinceField years => new NumberField<RestRow>(
            years.Name, years.Label, years.Words, (row, context) => WholeYears.Since(Of(years, row)?.Date(years.Column), context.Today), years.Unit,
            years.GroupSize, years.FirstGroup, Explaining(years.Explain), largerIsOlder: true),
        RestYearOfField year => new NumberField<RestRow>(
            year.Name, year.Label, year.Words, (row, _) => Of(year, row)?.Date(year.Column)?.Year, unit: string.Empty) { IsOverTime = true },
        RestAnniversaryField anniversary => new AnniversaryField<RestRow>(
            anniversary.Name, anniversary.Label, anniversary.Words, row => Of(anniversary, row)?.Date(anniversary.Column), anniversary.Turns.Write(_ => "{0}")),
        RestAfterField after => new FlagField<RestRow>(after.Name, after.Label, after.Words, (row, _) => IsAfter(after, Of(after, row))),
        RestMissingField absent => new FlagField<RestRow>(
            absent.Name, absent.Label, absent.Words, (row, _) => Of(absent, row) is { } asked && Says(absent.OnlyWhere, asked) ? !asked.HasValue(absent.Column) : null),
        RestTimeOfDayField time => new NumberField<RestRow>(
            time.Name, time.Label, time.Words, (row, _) => RestTimes.Minutes(Of(time, row)?.Time(time.Column)), unit: string.Empty,
            format: RestTimes.Written, read: RestTimes.InMinutes, expected: RestTimes.Expected, canGroup: false),
        RestMinutesPastField minutes => new NumberField<RestRow>(
            minutes.Name, minutes.Label, minutes.Words, (row, _) => MinutesPast(minutes.After, Of(minutes, row)), minutes.Unit, canGroup: false),
        RestWeekdayField weekday => new CategoryField<RestRow>(
            weekday.Name, weekday.Label, weekday.Words,
            row => Of(weekday, row)?.Date(weekday.Column) is { } day ? weekday.Names[DaysAfterMonday(day)] : null, weekday.Names),
        RestWeekOfField week => new CategoryField<RestRow>(week.Name, week.Label, week.Words, row => Week(Of(week, row)?.Date(week.Column))) { IsOverTime = true },
        RestMonthOfField month => new CategoryField<RestRow>(
            month.Name, month.Label, month.Words,
            row => Of(month, row) is { } asked ? asked.Text(month.Column) ?? (asked.Date(month.Column) is { } day ? Month(day) : null) : null) { IsOverTime = true },
        _ => throw new InvalidOperationException($"The query engine has no field for {field.GetType().Name}."),
    };

    public static string Written(DateOnly day) => day.ToString(DateFormat, CultureInfo.InvariantCulture);

    /// <summary>The month of a day as the data names it, "2026-12", so months sort in time order.</summary>
    public static string Month(DateOnly day) => day.ToString(MonthFormat, CultureInfo.InvariantCulture);

    /// <summary>A column's value as the model reads it; <c>null</c> when the row has none. All but numbers also sort this way.</summary>
    public static string? Written(RestRow? row, string column) =>
        row is null ? null
        : row.Text(column) is { } text ? text
        : row.Date(column) is { } date ? Written(date)
        : row.Time(column) is { } time ? RestTimes.Written(time)
        : row.Number(column)?.ToString(CultureInfo.InvariantCulture);

    /// <summary>The row the field's column is in: the row itself, or what is joined to it.</summary>
    private static RestRow? Of(RestField field, RestRow row) => field.From is null ? row : row.Joined;

    private static TextField<RestRow> BuildText(RestTextField field, string missing)
    {
        // How a row matches when a column has its code; without one only the text is looked in.
        Func<RestRow, string, bool>? matches = field.CodeColumn is { } code
            ? (row, asked) => QueryText.IsCodeOrName(Of(field, row)?.Text(code) ?? string.Empty, Of(field, row)?.Text(field.Column) ?? string.Empty, asked)
            : null;
        return new TextField<RestRow>(
            field.Name, field.Label, field.Words, row => Of(field, row)?.Text(field.Column), matches, field.Several,
            ignores: value => Ignores(field, value),
            groupKey: field.GroupLabel is null ? null : row => Of(field, row)?.Text(field.CodeColumn!),
            groupLabel: field.GroupLabel is { } label ? row => label.Write(column => Written(Of(field, row), column) ?? missing) : null);
    }

    private static bool Ignores(RestTextField field, string value)
    {
        var words = Word().Matches(value).Select(word => word.Value).ToList();
        return (words.Any(word => Holds(field.IgnoresAny, word)) && !value.Any(char.IsAsciiDigit))
            || (words.Count > 0 && words.TrueForAll(word => Holds(field.IgnoresOnly, word)));

        static bool Holds(IReadOnlyList<string> words, string word) => words.Contains(word, StringComparer.OrdinalIgnoreCase);
    }

    /// <summary>"rak A" as the data writes it: "A".</summary>
    private static Func<string, string>? Cleaning(IReadOnlyList<string> prefixes)
    {
        if (prefixes.Count == 0)
        {
            return null;
        }

        var written = new Regex($@"^(?:(?:{string.Join('|', prefixes.Select(Regex.Escape))})\s+)+", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
        return value => written.Replace(value.Trim(), string.Empty);
    }

    /// <summary>The file's other words, and the values the column can only have, so one that no row has now is still understood.</summary>
    private static Dictionary<string, IReadOnlyList<string>> Aliases(RestCategoryField field) =>
        field.KnownValues.Select(value => KeyValuePair.Create(QueryText.Words(value), (IReadOnlyList<string>)[value]))
            .Concat(field.Aliases.Select(alias => KeyValuePair.Create(QueryText.Words(alias.Key), alias.Value)))
            .GroupBy(alias => alias.Key, StringComparer.Ordinal)
            .ToDictionary(group => group.Key, group => group.Last().Value, StringComparer.Ordinal);

    private static Func<QueryContext, string>? Explaining(TextTemplate? template) =>
        template is null ? null : context => template.Write(_ => Written(context.Today));

    private static bool Says(RestOnlyWhere? onlyWhere, RestRow row) => onlyWhere is null || row.Text(onlyWhere.Column) == onlyWhere.Value;

    /// <summary>Null when the row has no time, or the field says nothing about it.</summary>
    private static bool? IsAfter(RestAfterField field, RestRow? row) =>
        row?.Time(field.Column) is { } time && Says(field.OnlyWhere, row) ? time > field.Limit : null;

    private static int? MinutesPast(RestAfterField field, RestRow? row) =>
        IsAfter(field, row) == true ? (int)(row!.Time(field.Column)!.Value - field.Limit).TotalMinutes : null;

    /// <summary>The week, Monday to Sunday: "2026-12-14 s/d 2026-12-20".</summary>
    private static string? Week(DateOnly? date) =>
        date is { } day && day.AddDays(-DaysAfterMonday(day)) is var monday ? $"{Written(monday)} s/d {Written(monday.AddDays(6))}" : null;

    private static int DaysAfterMonday(DateOnly day) => ((int)day.DayOfWeek + 6) % 7;

    [GeneratedRegex(@"\p{L}+")]
    private static partial Regex Word();
}
