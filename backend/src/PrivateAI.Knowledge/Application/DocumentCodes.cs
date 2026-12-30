using System.Globalization;
using System.Text.RegularExpressions;

namespace PrivateAI.Knowledge.Application;

/// <summary>The codes a question asks for.</summary>
/// <param name="Keys">A chunk with one of these mentions one of the codes.</param>
/// <param name="MustExist">
/// The code is written so clearly that when no document mentions it, nothing answers the question. The closest passage by
/// meaning is then about another machine or work order, and reads like an answer.
/// </param>
/// <param name="Written">The codes that must exist as the question writes them, in capitals: "M-15".</param>
internal sealed record AskedCodes(IReadOnlyList<string> Keys, bool MustExist, IReadOnlyList<string> Written);

/// <summary>
/// Reads codes such as "M-05" and "WO-2026-0134" in documents and questions. Meaning cannot tell them apart: "M-05" and "M-08"
/// have nearly the same vector. Every way of writing a code gives the same key: "wo-2026-134" and, as people shorten it,
/// "wo-134" and "#134".
/// </summary>
/// <remarks>
/// A letter and a number are not always a code: "jam 15", "Line 3", "H-14", "hari ke-12", "Q4-2026". In a question those only
/// put the chunks that have them first, and in a document one with a space or a single digit ("PPh 21", "K3") only answers a
/// question that writes the code clearly.
/// </remarks>
internal static partial class DocumentCodes
{
    private const int MinDigits = 2;

    /// <summary>"HX4410" is a code; "m05" may be "Mei 05".</summary>
    private const int MinDigitsWithoutDash = 3;

    /// <summary>A longer word is a word: "gedung-12".</summary>
    private const int MaxLetters = 4;

    /// <summary>Digits a number needs to stand for its code by itself: "yang 0131".</summary>
    private const int MinDigitsOfNumber = 3;

    private const char Joint = '-';
    private const char NumberMark = '#';
    private const char UnclearMark = '~';
    private const string Suffix = "nya";

    /// <summary>What Indonesian joins to a number that is no code: "ke-12", "H-14", "jam-10", "Rp500".</summary>
    private static readonly HashSet<string> CountingWords = new(StringComparer.Ordinal)
    {
        "ke", "h", "jam", "tgl", "hari", "bln", "thn", "umur", "usia", "no", "hal", "rp", "idr", "usd",
    };

    /// <summary>The keys of every code the texts mention, for the index.</summary>
    public static IReadOnlyList<string> KeysIn(params IReadOnlyList<string?> texts)
    {
        ArgumentNullException.ThrowIfNull(texts);

        var keys = new SortedSet<string>(StringComparer.Ordinal);
        foreach (var text in texts.OfType<string>())
        {
            foreach (var code in WrittenTogether(text))
            {
                keys.UnionWith(code.DigitCount >= MinDigits ? code.AllKeys : [UnclearMark + code.Key]);
            }

            keys.UnionWith(WithSpace(text).Select(code => UnclearMark + code.Key));
        }

        return [.. keys];
    }

    /// <summary>The codes a question asks for; <c>null</c> when it has none.</summary>
    public static AskedCodes? AskedIn(string question)
    {
        ArgumentNullException.ThrowIfNull(question);

        var together = WrittenTogether(question).ToList();
        var clear = together.Where(code => code.IsClear).ToList();
        if (clear.Count > 0)
        {
            return new AskedCodes([.. clear.SelectMany(code => new[] { code.Key, UnclearMark + code.Key }).Distinct()], MustExist: true, ClearlyWritten(question));
        }

        string[] keys =
        [
            .. together.Concat(WithSpace(question)).Select(code => code.Key),
            .. NumberWithZero().Matches(question).Select(match => NumberMark + Plain(match.Value)),
        ];
        return keys.Length == 0 ? null : new AskedCodes([.. keys.Distinct()], MustExist: false, []);
    }

    /// <summary>"SOP-HR-099" is one code, although "HR-099" is one of the ways to ask for it.</summary>
    private static IReadOnlyList<string> ClearlyWritten(string question) =>
    [
        .. Joined().Matches(question)
            .Select(match => WrittenTogether(match.Value).FirstOrDefault(code => code.IsClear)?.Written)
            .OfType<string>()
            .Distinct(),
    ];

    /// <summary>
    /// The earlier question about the code a follow-up names: "tekanan injeksi M-05 berapa?" becomes one about M-08 with
    /// "kalau M-08?", and "penyebab WO-2026-0134?" one about WO-2026-0131 with "kalau yang 0131?". As it was when either has no
    /// code. With both codes in it, half of what is found is about the one that is not asked for any more.
    /// </summary>
    public static string WithCodeOf(string message, string earlier)
    {
        ArgumentNullException.ThrowIfNull(message);
        ArgumentNullException.ThrowIfNull(earlier);

        var before = Joined().Matches(earlier).Where(match => IsClear(match.Value)).ToList();
        if (before.Count == 0 || CodeIn(message, before[^1].Value) is not { } code)
        {
            return earlier;
        }

        return Joined().Replace(earlier, match => IsClear(match.Value) ? code : match.Value);
    }

    /// <summary>
    /// The code a follow-up names. After "WO-2026-0134" that can also be "wo 131", "0131" and "yang 131", which are no code by
    /// themselves.
    /// </summary>
    private static string? CodeIn(string message, string earlierCode)
    {
        if (Joined().Matches(message).FirstOrDefault(match => IsClear(match.Value)) is { } clear)
        {
            return clear.Value;
        }

        var runs = RunsOf(earlierCode);
        if (Spaced().Matches(message).FirstOrDefault(match => RunsOf(match.Value)[0] == runs[0]) is { } spaced)
        {
            return spaced.Value.Replace(' ', Joint);
        }

        var last = Run().Matches(earlierCode).Last(match => !IsLetters(match.Value));
        return new[] { NumberWithZero().Match(message), NumberAfterWord().Match(message) }.FirstOrDefault(match => match.Success) is { } number
            && last.Length >= MinDigitsOfNumber
            && number.Length <= last.Length
                ? $"{earlierCode[..last.Index]}{number.Value.PadLeft(last.Length, '0')}"
                : null;
    }

    private static bool IsClear(string joined) => WrittenTogether(joined).Any(code => code.IsClear);

    /// <summary>
    /// Codes without a space in them. A code may come after a word: "laporan-wo-2026-0134" is that whole name, and also
    /// "wo-2026-0134".
    /// </summary>
    private static IEnumerable<Code> WrittenTogether(string text)
    {
        foreach (Match match in Joined().Matches(text))
        {
            var runs = RunsOf(match.Value);
            var places = Run().Matches(match.Value);
            var end = places[runs.Count - 1].Index + runs[^1].Length; // without the suffix
            for (var start = 0; start < runs.Count; start++)
            {
                if (IsLetters(runs[start]) && runs.Skip(start).Any(run => !IsLetters(run)))
                {
                    yield return new Code(
                        runs[start..], match.Value[places[start].Index..end], HasDash: match.Value.Any(sign => !char.IsLetterOrDigit(sign)));
                }
            }
        }
    }

    private static IEnumerable<Code> WithSpace(string text) =>
        Spaced().Matches(text).Select(match => new Code(RunsOf(match.Value), match.Value, HasDash: false));

    /// <summary>The letters and the digits in turn, without "-nya" at the end: "M-08nya" is "m" and "08".</summary>
    private static List<string> RunsOf(string text)
    {
        var runs = Run().Matches(text.ToLowerInvariant()).Select(match => match.Value).ToList();
        if (runs[^1] == Suffix)
        {
            runs.RemoveAt(runs.Count - 1);
        }

        return runs;
    }

    private static bool IsLetters(string run) => char.IsLetter(run[0]);

    /// <summary>A number without the zeros before it, as they are left out as often as not.</summary>
    private static string Plain(string digits) => digits.TrimStart('0') is { Length: > 0 } number ? number : "0";

    /// <param name="Runs">Its letters and digits in turn, starting with letters and with at least one number.</param>
    /// <param name="Text">The code as it stands in the text.</param>
    private sealed record Code(List<string> Runs, string Text, bool HasDash)
    {
        public string Written => Text.ToUpperInvariant();

        private List<string> Numbers { get; } = [.. Runs.Where(run => !IsLetters(run))];

        public string Key { get; } = string.Join(Joint, Runs.Select(run => IsLetters(run) ? run : Plain(run)));

        public int DigitCount => Numbers.Sum(number => number.Length);

        /// <summary>Its key, and those of the ways people shorten it.</summary>
        public IEnumerable<string> AllKeys
        {
            get
            {
                yield return Key;
                if (Numbers.Count > 1)
                {
                    yield return $"{Runs[0]}{Joint}{Plain(Numbers[^1])}";
                    yield return $"{Runs[0]}{Joint}{Plain(string.Concat(Numbers))}";
                }

                if (Numbers[^1].Length >= MinDigitsOfNumber)
                {
                    yield return NumberMark + Plain(Numbers[^1]);
                }
            }
        }

        /// <summary>Whether it cannot be anything but a code. The year in it proves nothing: "Q4-2026", "des-2026".</summary>
        public bool IsClear =>
            Runs[0].Length <= MaxLetters
            && !CountingWords.Contains(Runs[0])
            && Numbers.Where(number => !IsYear(number)).Sum(number => number.Length) >= (HasDash ? MinDigits : MinDigitsWithoutDash);

        private static bool IsYear(string number) =>
            number.Length == 4 && int.Parse(number, CultureInfo.InvariantCulture) is >= 1900 and < 2100;
    }

    [GeneratedRegex(@"[\p{L}0-9]+(?:[-/][\p{L}0-9]+)*")]
    private static partial Regex Joined();

    [GeneratedRegex(@"(?<![\p{L}0-9/-])\p{L}{1,4} [0-9]+(?:[-/][0-9]+)*(?![\p{L}0-9])")]
    private static partial Regex Spaced();

    /// <summary>A number that starts with a zero is no amount: "0131". Not a time or a decimal, as in "08.00".</summary>
    [GeneratedRegex(@"(?<![\p{L}0-9.,:/-])0[0-9]{2,}(?![\p{L}0-9/-]|[.,:][0-9])")]
    private static partial Regex NumberWithZero();

    /// <summary>"Yang 131", "nomor 131": only read after a question about a code.</summary>
    [GeneratedRegex(@"(?<=\b(?:yang|yng|yg|nomor|nomer|no) )[0-9]{3,}(?![\p{L}0-9/-]|[.,:][0-9])", RegexOptions.IgnoreCase)]
    private static partial Regex NumberAfterWord();

    [GeneratedRegex(@"\p{L}+|[0-9]+")]
    private static partial Regex Run();
}
