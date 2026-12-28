using System.Globalization;
using System.Text.RegularExpressions;
using PrivateAI.Sources.Querying;

namespace PrivateAI.Sources.Connectors.Rest;

/// <summary>Turns a field of a connector file into the query engine's field that reads its column.</summary>
internal static partial class RestFields
{
    private const string DateFormat = "yyyy-MM-dd";
    private const string MonthFormat = "yyyy-MM";

    public static Field<RestRow> Build(RestField field) => field switch
    {
        RestTextField text => new TextField<RestRow>(
            text.Name, text.Label, text.Words, row => row.Text(text.Column), Matching(text), text.Several, ignores: value => Ignores(text, value)),
        RestCategoryField category => new CategoryField<RestRow>(
            category.Name, category.Label, category.Words, row => row.Text(category.Column), category.Ladder, Cleaning(category.DropsPrefix)),
        RestDateField date => new DateField<RestRow>(date.Name, date.Label, date.Words, row => row.Date(date.Column)),
        RestYearsSinceField years => new NumberField<RestRow>(
            years.Name, years.Label, years.Words, (row, context) => WholeYears.Since(row.Date(years.Column), context.Today), years.Unit,
            years.GroupSize, years.FirstGroup, Explaining(years.Explain), largerIsOlder: true),
        RestYearOfField year => new NumberField<RestRow>(
            year.Name, year.Label, year.Words, (row, _) => row.Date(year.Column)?.Year, unit: string.Empty),
        RestAnniversaryField anniversary => new AnniversaryField<RestRow>(
            anniversary.Name, anniversary.Label, anniversary.Words, row => row.Date(anniversary.Column), anniversary.Turns.Write(_ => "{0}")),
        _ => throw new InvalidOperationException($"The query engine has no field for {field.GetType().Name}."),
    };

    public static string? Written(DateOnly? date) => date is { } day ? Written(day) : null;

    public static string Written(DateOnly day) => day.ToString(DateFormat, CultureInfo.InvariantCulture);

    /// <summary>The month of a day as the data names it, "2026-12", so months sort in time order.</summary>
    public static string Month(DateOnly day) => day.ToString(MonthFormat, CultureInfo.InvariantCulture);

    /// <summary>How a row matches when a column has its code; <c>null</c> to only look in the text.</summary>
    private static Func<RestRow, string, bool>? Matching(RestTextField field) => field.CodeColumn is { } code
        ? (row, asked) => QueryText.IsCodeOrName(row.Text(code) ?? string.Empty, row.Text(field.Column) ?? string.Empty, asked)
        : null;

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

    private static Func<QueryContext, string>? Explaining(TextTemplate? template) =>
        template is null ? null : context => template.Write(_ => Written(context.Today));

    [GeneratedRegex(@"\p{L}+")]
    private static partial Regex Word();
}
