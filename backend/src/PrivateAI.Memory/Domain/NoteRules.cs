using System.Text.RegularExpressions;

namespace PrivateAI.Memory.Domain;

/// <summary>Why something cannot be remembered.</summary>
public enum NoteProblem
{
    Empty,
    TooLong,

    /// <summary>A password, a token or a key. Notes are read by a model and shown on a page, and are no place for one.</summary>
    Secret,
}

/// <summary>What may be a note.</summary>
public static partial class NoteRules
{
    /// <returns><c>null</c> when it may be one.</returns>
    public static NoteProblem? ProblemOf(string? text)
    {
        if (string.IsNullOrWhiteSpace(text))
        {
            return NoteProblem.Empty;
        }

        var line = OneLine(text);
        return HoldsSecret(line) ? NoteProblem.Secret
            : line.Length > MemoryNote.MaxTextLength ? NoteProblem.TooLong
            : null;
    }

    public static string OneLine(string text)
    {
        ArgumentNullException.ThrowIfNull(text);

        return string.Join(' ', text.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));
    }

    /// <summary>
    /// Goes by what comes after the word, as a note may well be about passwords: "password kantor diganti tiap 90 hari". Better one
    /// too many: what is refused can be written differently, and what is kept is read by everyone who sees the page.
    /// </summary>
    private static bool HoldsSecret(string line) =>
        KnownKey().IsMatch(line) || NamedValue().IsMatch(line) || NamedCode().IsMatch(line) || LongToken().Matches(line).Any(token => LooksRandom(token.Value));

    private static bool LooksRandom(string token) => token.Any(char.IsDigit) && token.Any(char.IsAsciiLetterLower) && token.Any(char.IsAsciiLetterUpper);

    /// <summary>Keys that say by their beginning what they are.</summary>
    [GeneratedRegex(@"-----BEGIN|\b(?:sk|pk|rk)[-_][\w-]{12,}|\bgh[a-z]_\w{20,}|\bgithub_pat_\w+|\bxox[a-z]-[\w-]+|\bAKIA[0-9A-Z]{12,}|\bAIza[\w-]{20,}|\beyJ[\w-]{10,}\.")]
    private static partial Regex KnownKey();

    /// <summary>"password wifi: rahasia", "PIN-nya adalah 1234".</summary>
    [GeneratedRegex(@"\b(?:password|passwd|pwd|passphrase|kata ?sandi|sandi|pin|otp|token|api[ -]?key|secret|kunci api)(?:[- ]?(?:nya|ku))?(?: [\w-]+){0,4}?(?:\s*[:=]\s*|\s+(?:adalah|is)\s+)\S", RegexOptions.IgnoreCase)]
    private static partial Regex NamedValue();

    /// <summary>"pin atm 482913", "password wifi Gudang2027": what follows is a code, and not "90 hari".</summary>
    [GeneratedRegex(@"\b(?:password|passwd|pwd|passphrase|kata ?sandi|sandi|pin|otp|token|api[ -]?key|secret|kunci api)(?:[- ]?(?:nya|ku))?(?: [\w-]+){0,3}? (?:\d{4,}|(?=\S*\d)(?=\S*[a-z])\S{6,})", RegexOptions.IgnoreCase)]
    private static partial Regex NamedCode();

    [GeneratedRegex(@"[A-Za-z0-9+/_=-]{24,}")]
    private static partial Regex LongToken();
}
