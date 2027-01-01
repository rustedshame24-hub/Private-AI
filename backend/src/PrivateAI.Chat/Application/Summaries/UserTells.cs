using System.Text.RegularExpressions;

namespace PrivateAI.Chat.Application.Summaries;

/// <summary>
/// Whether a message may tell something about the user, so that the model has to read it for a summary. "Jelaskan konsep 5S" does
/// not: that it was asked is all there is to keep, and code can write that down.
/// </summary>
/// <remarks>
/// Measured with llama3.1:8b: given everything, it copied the explanations instead of summarising, took up to 48 seconds and was
/// refused for it; given only these messages it kept the facts of every conversation tried, in 5 to 9 seconds. When in doubt the
/// model reads it.
/// </remarks>
internal static partial class UserTells
{
    public static bool Something(string message)
    {
        ArgumentNullException.ThrowIfNull(message);

        return Themselves().IsMatch(message)
            || !(AsksToExplain().IsMatch(message) || (message.Contains('?', StringComparison.Ordinal) && !message.Any(char.IsAsciiDigit)));
    }

    /// <summary>"aku", "kami", and "anggaranku".</summary>
    [GeneratedRegex(@"\b(?:aku|saya|kami|kita|gue|gua|gw|i|i'm|my|we|our|us)\b|\p{L}{3}ku\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex Themselves();

    [GeneratedRegex(@"^\W*(?:(?:tolong|coba|bisa|please)\s+)*(?:jelaskan|terangkan|ceritakan|apa itu|apa beda|apa arti|explain|what is|what are)", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex AsksToExplain();
}
