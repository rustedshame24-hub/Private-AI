using System.Text.RegularExpressions;
using PrivateAI.Memory.Domain;
using PrivateAI.SharedKernel.Questions;

namespace PrivateAI.Memory.Application;

/// <param name="Text">What to remember, in the user's words; empty when they did not say what.</param>
/// <param name="AlsoAsks">Whether the message has a question as well, which is not answered by remembering something.</param>
internal sealed record Remember(string Text, bool AlsoAsks);

/// <summary>
/// Reads from the words of a message whether the user wants something to be remembered: "ingat ini: aku di bagian Gudang". Strict,
/// as what it takes is saved at once: "ingat nggak, dulu kita bahas genset?" is a question, and "ingatkan aku besok" wants a reminder.
/// </summary>
internal static partial class RememberRequest
{
    // The user asks whether the assistant remembers, or about it.
    private static readonly HashSet<string> Asking = new(StringComparer.Ordinal)
    {
        "apa", "apakah", "siapa", "berapa", "kapan", "mana", "dimana", "gimana", "bagaimana", "kenapa", "mengapa", "nggak", "ngga", "gak", "ga", "gk", "enggak", "tidak", "kan", "kah",
    };

    /// <returns><c>null</c> when the message asks for anything else.</returns>
    public static Remember? Read(string message)
    {
        ArgumentNullException.ThrowIfNull(message);

        var line = string.Join(' ', message.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));
        var (text, mayBeQuestion) = Explicit().Match(line) is { Success: true } said ? (said.Groups["what"].Value, false)
            : Plain().Match(line) is { Success: true } plain ? (plain.Groups["what"].Value, true)
            : AtTheEnd().Match(line) is { Success: true } after ? (after.Groups["what"].Value, true)
            : (null, false);
        if (text is null)
        {
            return null;
        }

        var sentences = Sentence().Split(text).Where(sentence => sentence.Length > 0).ToList();
        var told = sentences.Where(sentence => !sentence.EndsWith('?')).ToList();
        if (sentences.Count > 0 && told.Count == 0)
        {
            // "Ingat ini ya?" says nothing yet, and "ingat ini: anggaranku berapa?" asks.
            return null;
        }

        return mayBeQuestion && IsQuestion(sentences[0]) ? null : new Remember(Clean(string.Join(' ', told)), AlsoAsks: told.Count < sentences.Count);
    }

    /// <summary>A message that is sent to be remembered, without words that say so.</summary>
    /// <returns><c>null</c> when it asks something.</returns>
    public static Remember? ReadAll(string message)
    {
        var line = NoteRules.OneLine(message);
        return line.EndsWith('?') || new QuestionText(line).Words.Take(4).Any(Asking.Contains) ? null : new Remember(line, AlsoAsks: false);
    }

    /// <summary>Only for a message without "ini" or a colon, which may as well be a question without its mark.</summary>
    private static bool IsQuestion(string sentence) =>
        sentence.EndsWith('?') || new QuestionText(sentence).Words.ToList() is var words && (words.Count < 2 || Asking.Contains(words[^1]) || words.Take(4).Any(Asking.Contains));

    private static string Clean(string text) => Closing().Replace(text.Trim(), "").Trim(' ', ',', ';', ':', '"', '“', '”', '.').Trim();

    private const string Politely = @"^(?:(?:tolong|tlg|please|plis|coba|mohon|kamu harus|oh iya|oiya|oh ya|btw|eh|oke|ok|nah|dan)[, ]+)*";

    /// <summary>"Ingat ini: …", "ingat ya, …", "catat: …".</summary>
    [GeneratedRegex(Politely + @"(?:(?:di)?(?:ingat|inget|catat|remember|note)(?:lah)?(?: (?:ini|itu|ya+|yah|baik-baik|this|that))+\b|(?:simpan|save) (?:ini|this)\b|(?:ingat|inget|catat|remember|note)(?= ?[:,]))(?: ya+)?[\s,:.!–-]*(?<what>.*)$", RegexOptions.IgnoreCase)]
    private static partial Regex Explicit();

    /// <summary>"Ingat bahwa …", "inget kalau aku …", "ingat aku …".</summary>
    [GeneratedRegex(Politely + @"(?:(?:ingat|inget|catat|remember)(?: ya)? (?:bahwa|bahwasanya|kalau|kalo|klo|that)|(?:ingat|inget|remember)(?= (?:aku|saya|sya|gue|gua|gw|kami|kita|nama|namaku|i|my|we)\b)) (?<what>.+)$", RegexOptions.IgnoreCase)]
    private static partial Regex Plain();

    /// <summary>"Aku alergi kacang, tolong diingat ya".</summary>
    [GeneratedRegex(@"^(?<what>.+?)\s*[,.;!–-]\s*(?:(?:tolong|tlg|mohon|please) )?(?:di)?(?:ingat|inget|catat|remember)(?: (?:ini|itu|ya+|yah|baik-baik|this|that))*[.! ]*$", RegexOptions.IgnoreCase)]
    private static partial Regex AtTheEnd();

    [GeneratedRegex(@"(?<=[.!?])\s+")]
    private static partial Regex Sentence();

    /// <summary>What only ends the request: "… ya", "… oke".</summary>
    [GeneratedRegex(@"[\s,.]+(?:ya+|yah|oke|ok|dong|please|makasih)[\s.!]*$", RegexOptions.IgnoreCase)]
    private static partial Regex Closing();
}
