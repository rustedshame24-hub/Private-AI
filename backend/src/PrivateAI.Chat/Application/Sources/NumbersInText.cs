using System.Globalization;
using System.Text.RegularExpressions;

namespace PrivateAI.Chat.Application.Sources;

/// <summary>A number as a text writes it.</summary>
/// <param name="Text">"1.450", "dua puluh lima".</param>
/// <param name="Values">Everything it may mean: 1450, and 1.45 where a dot marks the decimals.</param>
/// <param name="IsLoose">
/// Often no number at all: "satu" in "salah satu", "kedua" for "both". It explains a number elsewhere, but proves nothing itself.
/// </param>
internal sealed record WrittenNumber(string Text, IReadOnlyList<decimal> Values, bool IsLoose = false);

/// <summary>
/// Reads the numbers in a text, in digits and in words, so that "4 jam" and "empat jam", or "1.450" and "1450", can be compared.
/// </summary>
internal static partial class NumbersInText
{
    private const decimal Belas = 10;
    private const decimal Puluh = 10;
    private const decimal Ratus = 100;

    /// <summary>What a decimal holds. A longer number, such as an account number, is compared by its first digits.</summary>
    private const int MaxDigits = 28;

    private const decimal MaxScaled = 1_000_000_000_000;

    private static readonly Dictionary<string, decimal> Units = InOrder(
        ["nol", "satu", "dua", "tiga", "empat", "lima", "enam", "tujuh", "delapan", "sembilan"],
        ["zero", "one", "two", "three", "four", "five", "six", "seven", "eight", "nine"]);

    // Complete by themselves, and may be followed by a smaller one: "seratus dua puluh".
    private static readonly Dictionary<string, decimal> Whole = new(StringComparer.Ordinal)
    {
        ["sepuluh"] = 10,
        ["sebelas"] = 11,
        ["seratus"] = 100,
        ["ten"] = 10,
        ["eleven"] = 11,
        ["twelve"] = 12,
    };

    private static readonly Dictionary<string, decimal> Scales = new(StringComparer.Ordinal)
    {
        ["ribu"] = 1_000,
        ["juta"] = 1_000_000,
        ["miliar"] = 1_000_000_000,
        ["milyar"] = 1_000_000_000,
    };

    private static readonly Dictionary<string, decimal> OneOfAScale = new(StringComparer.Ordinal)
    {
        ["seribu"] = 1_000,
        ["sejuta"] = 1_000_000,
    };

    private static readonly Dictionary<string, decimal> Loose = new(
        InOrder(
            ["kosong", "pertama", "kedua", "ketiga", "keempat", "kelima", "keenam", "ketujuh", "kedelapan", "kesembilan", "kesepuluh"],
            ["none", "first", "second", "third"]),
        StringComparer.Ordinal)
    {
        ["satu"] = 1,
        ["one"] = 1,
        ["setengah"] = 0.5m,
        ["separuh"] = 0.5m,
        ["half"] = 0.5m,
    };

    public static IReadOnlyList<WrittenNumber> Read(string text)
    {
        ArgumentNullException.ThrowIfNull(text);

        var numbers = new List<WrittenNumber>();
        var tokens = Token().Matches(text);
        for (var index = 0; index < tokens.Count;)
        {
            var token = tokens[index];
            if (char.IsAsciiDigit(token.Value[0]))
            {
                var scale = index + 1 < tokens.Count && IsNext(text, token, tokens[index + 1])
                    ? Scales.GetValueOrDefault(Word(tokens[index + 1]))
                    : 0;
                numbers.AddRange(InDigits(token.Value, scale));
                index += scale == 0 ? 1 : 2;
            }
            else if (InWords(text, tokens, index) is { } words)
            {
                numbers.Add(words.Number);
                index += words.Count;
            }
            else
            {
                index++;
            }
        }

        return numbers;
    }

    /// <summary>The numbers a model wrote that are in none of the texts it had, as it wrote them. Loose ones and those of a list are passed over.</summary>
    public static IReadOnlyList<string> NotIn(string written, IEnumerable<string> texts)
    {
        ArgumentNullException.ThrowIfNull(written);

        var known = texts.SelectMany(Read).SelectMany(number => number.Values).ToHashSet();
        return
        [
            .. Read(ListNumber().Replace(written, ""))
                .Where(number => !number.IsLoose && !number.Values.Any(known.Contains))
                .Select(number => number.Text)
                .Distinct(StringComparer.OrdinalIgnoreCase),
        ];
    }

    /// <summary>"1.450" may be 1450 or 1.45; "01.12.2026" is three numbers. With a scale: "2,5 juta" is also 2500000.</summary>
    private static IEnumerable<WrittenNumber> InDigits(string digits, decimal scale)
    {
        var parts = digits.Split('.', ',', ':');
        var marks = digits.Where(sign => !char.IsAsciiDigit(sign)).ToList();
        var grouped = parts.Skip(1).All(part => part.Length == 3) && parts[0].Length <= 3 && parts[0] != "0";
        string[] values = marks.Count switch
        {
            0 => [digits],
            1 when grouped => [string.Concat(parts), $"{parts[0]}.{parts[1]}"],
            1 => [$"{parts[0]}.{parts[1]}"],
            _ when marks.Distinct().Count() == 1 && grouped => [string.Concat(parts)],
            _ when marks.SkipLast(1).Distinct().Count() == 1 && marks[^1] != marks[0] => [$"{string.Concat(parts.SkipLast(1))}.{parts[^1]}"],
            _ => [],
        };
        if (values.Length == 0)
        {
            return parts.Select(part => new WrittenNumber(part, Parsed([part], scale: 0)));
        }

        return [new WrittenNumber(digits, Parsed(values, scale))];
    }

    private static List<decimal> Parsed(IEnumerable<string> values, decimal scale)
    {
        var parsed = new List<decimal>();
        foreach (var value in values)
        {
            var number = decimal.Parse(value.Length > MaxDigits ? value[..MaxDigits] : value, NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture);
            parsed.Add(number);
            if (scale > 0 && number < MaxScaled)
            {
                parsed.Add(number * scale);
            }
        }

        return parsed;
    }

    /// <summary>The number that starts at a word, and how many words it takes; <c>null</c> when the word is none.</summary>
    private static (WrittenNumber Number, int Count)? InWords(string text, MatchCollection tokens, int start)
    {
        decimal total = 0;
        decimal group = 0;
        decimal? unit = null;
        var index = start;
        for (; index < tokens.Count && (index == start || IsNext(text, tokens[index - 1], tokens[index])); index++)
        {
            var word = Word(tokens[index]);
            if (unit is null && Units.TryGetValue(word, out var one))
            {
                unit = one;
            }
            else if (unit is null && group == 0 && Whole.TryGetValue(word, out var whole))
            {
                group = whole;
            }
            else if (unit is null && group >= Ratus && Whole.TryGetValue(word, out var after) && after < Ratus)
            {
                group += after;
            }
            else if (unit is null && group == 0 && total == 0 && OneOfAScale.TryGetValue(word, out var scaled))
            {
                total = scaled;
            }
            else if (unit is { } times && word is "belas" or "puluh" or "ratus")
            {
                group += word == "belas" ? times + Belas : times * (word == "puluh" ? Puluh : Ratus);
                unit = null;
            }
            else if (group + (unit ?? 0) > 0 && Scales.TryGetValue(word, out var scale))
            {
                total += (group + (unit ?? 0)) * scale;
                group = 0;
                unit = null;
            }
            else
            {
                break;
            }
        }

        if (index == start)
        {
            return Loose.TryGetValue(Word(tokens[start]), out var loose) ? (new WrittenNumber(tokens[start].Value, [loose], IsLoose: true), 1) : null;
        }

        var last = tokens[index - 1];
        return (
            new WrittenNumber(
                text[tokens[start].Index..(last.Index + last.Length)],
                [total + group + (unit ?? 0)],
                IsLoose: index == start + 1 && Loose.ContainsKey(Word(last))),
            index - start);
    }

    /// <summary>Words that stand for 0, 1, 2 and so on, in that order.</summary>
    private static Dictionary<string, decimal> InOrder(params string[][] languages) =>
        languages
            .SelectMany(words => words.Select((word, value) => (Word: word, Value: (decimal)value)))
            .ToDictionary(number => number.Word, number => number.Value, StringComparer.Ordinal);

    /// <summary>Whether only a space or a dash is between two words: "dua puluh".</summary>
    private static bool IsNext(string text, Match before, Match after) => text[(before.Index + before.Length)..after.Index] is " " or "-";

    private static string Word(Match token) => token.Value.ToLowerInvariant();

    [GeneratedRegex(@"[0-9]+(?:[.,:][0-9]+)*|\p{L}+")]
    private static partial Regex Token();

    /// <summary>"1. Matikan mesin": counts the lines, says nothing.</summary>
    [GeneratedRegex(@"^[ \t*-]*[0-9]{1,2}[.)](?=\s)", RegexOptions.Multiline)]
    private static partial Regex ListNumber();
}
