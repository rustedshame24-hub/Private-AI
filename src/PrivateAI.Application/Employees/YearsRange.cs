using System.Globalization;
using System.Text.RegularExpressions;

namespace PrivateAI.Application.Employees;

/// <summary>
/// Whole years the user asked about (umur, masa kerja) as an inclusive range; either end may be open. Read from the
/// comparison as the user wrote it (">50", "di atas 50", "minimal 5", "30-40", "belum 2 tahun"), so the model never
/// has to turn "more than 50" into "51 or more" itself: small models miscount (measured with the attendance charts).
/// </summary>
internal sealed partial record YearsRange(int? Min, int? Max)
{
    // Checked in this order: "50 tahun ke atas" holds "atas" too, and ">=" holds ">".
    private static readonly string[] AtLeast = ["tidak kurang", ">=", "≥", "=>", "minimal", "minimum", "paling sedikit", "sedikitnya", "setidaknya", "at least", "ke atas", "keatas", "atau lebih", "or more"];
    private static readonly string[] AtMost = ["tidak lebih", "<=", "≤", "=<", "maksimal", "maksimum", "paling lama", "paling banyak", "at most", "ke bawah", "kebawah", "atau kurang", "or less"];
    private static readonly string[] MoreThan = [">", "lebih", "atas", "melebihi", "over", "more", "above", "older", "longer"];
    private static readonly string[] LessThan = ["<", "kurang", "bawah", "belum", "under", "less", "below", "younger", "shorter"];

    public bool Contains(int years) => (Min is null || years >= Min) && (Max is null || years <= Max);

    /// <summary>"51 years or more", "30 to 40 years": what the code looked for, in words the model can pass on.</summary>
    public string Describe() => (Min, Max) switch
    {
        ({ } min, { } max) when min == max => $"exactly {Years(min)}",
        ({ } min, { } max) => string.Create(CultureInfo.InvariantCulture, $"{min} to {max} years"),
        ({ } min, null) => $"{Years(min)} or more",
        (null, { } max) => $"{Years(max)} or less",
        _ => "any number of years",
    };

    private static string Years(int years) => string.Create(CultureInfo.InvariantCulture, $"{years} {(years == 1 ? "year" : "years")}");

    /// <summary>The range the text asks for, or null without one whole number or two (a range).</summary>
    public static YearsRange? Parse(string text)
    {
        ArgumentNullException.ThrowIfNull(text);

        var numbers = Number().Matches(text).Select(match => match.Value).ToList();
        if (numbers.Count is 0 or > 2 || numbers.Any(number => !int.TryParse(number, NumberStyles.None, CultureInfo.InvariantCulture, out _)))
        {
            return null;
        }

        var values = numbers.Select(number => int.Parse(number, CultureInfo.InvariantCulture)).Order().ToList();
        if (values.Count == 2)
        {
            return new YearsRange(values[0], values[1]);
        }

        var years = values[0];
        var words = text.ToLowerInvariant();
        var orEqual = words.Contains("sama", StringComparison.Ordinal) || words.Contains("equal", StringComparison.Ordinal);
        return words switch
        {
            _ when Has(words, AtLeast) || (orEqual && Has(words, MoreThan)) => new YearsRange(years, null),
            _ when Has(words, AtMost) || (orEqual && Has(words, LessThan)) => new YearsRange(null, years),
            _ when Has(words, MoreThan) => new YearsRange(years + 1, null),
            _ when Has(words, LessThan) => new YearsRange(null, years - 1),
            _ => new YearsRange(years, years),
        };
    }

    private static bool Has(string words, string[] phrases) => phrases.Any(phrase => words.Contains(phrase, StringComparison.Ordinal));

    // Decimals ("2,5") are one match, so they are refused rather than read as the range 2 to 5.
    [GeneratedRegex(@"\d+(?:[.,]\d+)?")]
    private static partial Regex Number();
}
