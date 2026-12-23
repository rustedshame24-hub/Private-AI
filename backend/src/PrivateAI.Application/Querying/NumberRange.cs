using System.Globalization;
using System.Text.RegularExpressions;

namespace PrivateAI.Application.Querying;

/// <summary>
/// Whole numbers the user asked about (umur, masa kerja, a year) as an inclusive range; either end may be open. Read
/// from the comparison as the user wrote it (">50", "di atas 50", "minimal 5", "30-40", "belum 2 tahun", "sebelum 2018",
/// "90-an"), so the model never has to turn "more than 50" into "51 or more" itself: small models miscount (measured
/// with the attendance charts).
/// </summary>
internal sealed partial record NumberRange(int? Min, int? Max)
{
    // Checked in this order: "50 tahun ke atas" holds "atas" too, and ">=" holds ">".
    private static readonly string[] AtLeast =
        ["tidak kurang", ">=", "≥", "=>", "minimal", "minimum", "paling sedikit", "sedikitnya", "setidaknya", "at least", "ke atas", "keatas", "atau lebih", "or more", "sejak", "mulai", "since"];

    private static readonly string[] AtMost =
        ["tidak lebih", "<=", "≤", "=<", "maksimal", "maksimum", "paling lama", "paling banyak", "at most", "ke bawah", "kebawah", "atau kurang", "or less", "sampai", "hingga", "until"];

    private static readonly string[] MoreThan = [">", "lebih", "atas", "melebihi", "over", "more", "above", "older", "longer", "setelah", "sesudah", "after"];
    private static readonly string[] LessThan = ["<", "kurang", "bawah", "belum", "under", "less", "below", "younger", "shorter", "sebelum", "before"];

    public bool Contains(int value) => (Min is null || value >= Min) && (Max is null || value <= Max);

    /// <summary>"51 or more", "30 to 40": what the code looked for, in words the model can pass on.</summary>
    public string Describe(string unit)
    {
        var suffix = unit.Length == 0 ? string.Empty : $" {unit}";
        return (Min, Max) switch
        {
            ({ } min, { } max) when min == max => string.Create(CultureInfo.InvariantCulture, $"exactly {min}{suffix}"),
            ({ } min, { } max) => string.Create(CultureInfo.InvariantCulture, $"{min} to {max}{suffix}"),
            ({ } min, null) => string.Create(CultureInfo.InvariantCulture, $"{min}{suffix} or more"),
            (null, { } max) => string.Create(CultureInfo.InvariantCulture, $"{max}{suffix} or less"),
            _ => "any value",
        };
    }

    /// <summary>"08:11 or more": the same, with each number written by <paramref name="written"/> (a time of day).</summary>
    public string Describe(Func<int, string> written)
    {
        ArgumentNullException.ThrowIfNull(written);
        return (Min, Max) switch
        {
            ({ } min, { } max) when min == max => $"exactly {written(min)}",
            ({ } min, { } max) => $"{written(min)} to {written(max)}",
            ({ } min, null) => $"{written(min)} or more",
            (null, { } max) => $"{written(max)} or less",
            _ => "any value",
        };
    }

    /// <summary>The range the text asks for, or null without one whole number or two (a range).</summary>
    public static NumberRange? Parse(string text)
    {
        ArgumentNullException.ThrowIfNull(text);

        // "90-an", "1990an", "tahun 80an": a decade.
        if (Decade().Match(text) is { Success: true } decade)
        {
            var start = int.Parse(decade.Groups["start"].Value, CultureInfo.InvariantCulture);
            start = start switch
            {
                < 100 and >= 30 => 1900 + start,
                < 100 => 2000 + start,
                _ => start,
            };
            return new NumberRange(start, start + 9);
        }

        var numbers = Number().Matches(text).Select(match => match.Value).ToList();
        if (numbers.Count is 0 or > 2 || numbers.Any(number => !int.TryParse(number, NumberStyles.None, CultureInfo.InvariantCulture, out _)))
        {
            return null;
        }

        var values = numbers.Select(number => int.Parse(number, CultureInfo.InvariantCulture)).Order().ToList();
        if (values.Count == 2)
        {
            return new NumberRange(values[0], values[1]);
        }

        var value = values[0];
        var words = text.ToLowerInvariant();
        var orEqual = words.Contains("sama", StringComparison.Ordinal) || words.Contains("equal", StringComparison.Ordinal);
        return words switch
        {
            _ when Has(words, AtLeast) || (orEqual && Has(words, MoreThan)) => new NumberRange(value, null),
            _ when Has(words, AtMost) || (orEqual && Has(words, LessThan)) => new NumberRange(null, value),
            _ when Has(words, MoreThan) => new NumberRange(value + 1, null),
            _ when Has(words, LessThan) => new NumberRange(null, value - 1),
            _ => new NumberRange(value, value),
        };
    }

    private static bool Has(string words, string[] phrases) => phrases.Any(phrase => words.Contains(phrase, StringComparison.Ordinal));

    // Decimals ("2,5") are one match, so they are refused rather than read as the range 2 to 5.
    [GeneratedRegex(@"\d+(?:[.,]\d+)?")]
    private static partial Regex Number();

    [GeneratedRegex(@"\b(?<start>(?:19|20)?\d0)\s*-?\s*an\b", RegexOptions.IgnoreCase)]
    private static partial Regex Decade();
}
