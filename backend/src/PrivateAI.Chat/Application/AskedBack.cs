using System.Text.RegularExpressions;
using PrivateAI.Chat.Domain;

namespace PrivateAI.Chat.Application;

/// <summary>
/// The answer to a message that may mean more than one question: which of them, with a letter for each (ADR-0031). Written by
/// code, so it takes no round of the model, and a letter needs no reading by the model either.
/// </summary>
internal static partial class AskedBack
{
    /// <summary>The questions with their letters: A, B, C.</summary>
    public static IReadOnlyList<MessageChoice> Choices(params IReadOnlyList<string> questions)
    {
        ArgumentNullException.ThrowIfNull(questions);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(questions.Count, MessageChoice.Max);

        return [.. questions.Select((question, index) => new MessageChoice(((char)('A' + index)).ToString(), Written(question)))];
    }

    /// <summary>What the user reads. The choices are in the text too, for those who read it without buttons.</summary>
    public static string Text(IReadOnlyList<MessageChoice> choices)
    {
        ArgumentNullException.ThrowIfNull(choices);

        return string.Join('\n',
        [
            "Maksudnya yang mana?",
            .. choices.Select(choice => $"{choice.Letter}. {choice.Question}"),
            string.Empty,
            $"Ketik {string.Join(" atau ", choices.Select(choice => choice.Letter))}, atau tulis pertanyaan lain.",
        ]);
    }

    /// <summary>The choice a message names by its letter and nothing else: "a", "B.", "yang a aja"; <c>null</c> for any other message.</summary>
    public static MessageChoice? Chosen(IReadOnlyList<MessageChoice> choices, string message)
    {
        ArgumentNullException.ThrowIfNull(choices);
        ArgumentNullException.ThrowIfNull(message);

        return OneLetter().Match(message) is { Success: true } match
            ? choices.FirstOrDefault(choice => string.Equals(choice.Letter, match.Groups["letter"].Value, StringComparison.OrdinalIgnoreCase))
            : null;
    }

    /// <summary>Whether two texts say the same, letter case and punctuation aside.</summary>
    public static bool SaysTheSame(string left, string right) => Key(left) == Key(right);

    private static string Key(string text) => string.Concat(text.Where(char.IsLetterOrDigit)).ToUpperInvariant();

    // On one line, with a capital: a message may have been typed over several.
    private static string Written(string question)
    {
        var text = string.Join(' ', question.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));
        return text.Length == 0 ? text : char.ToUpperInvariant(text[0]) + text[1..];
    }

    [GeneratedRegex(
        @"^\s*(?:(?:yang|yng|yg|pilih|pilihan|opsi|jawaban)\s+)*(?<letter>[a-z])\s*[.):]?\s*(?:(?:aja|saja|dong|ya)\s*)*[.!]?\s*$",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex OneLetter();
}
