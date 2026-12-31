using System.Text;

namespace PrivateAI.Learning.Domain;

/// <summary>
/// Looks for words in an answer as a person reads it: without its markdown, whatever the letter case, and never inside a longer
/// word or number. "4 jam" is not in "14 jam", nor "Agus" in "Agustus".
/// </summary>
internal static class AnswerText
{
    private const char Either = '/';
    private const string Markdown = "*`";
    private const string Dashes = "‐‑‒–—";
    private const string NumberSeparators = ".,:";

    /// <summary>How a model says in its own words that there is no answer. The application's own words are an ending of the answer.</summary>
    private static readonly string[] NotFound =
    [
        "tidak ditemukan", "tidak menemukan", "tidak dapat menemukan", "tidak bisa menemukan", "belum ditemukan", "tidak ada informasi",
        "tidak memiliki informasi", "tidak ada data", "belum ada data", "tidak ada catatan", "tidak disebutkan", "tidak terdapat", "tidak tercantum",
        "tidak tercatat", "tidak dijelaskan", "tidak memuat", "tidak tersedia", "tidak ada di dokumen", "tidak ada dalam dokumen",
        "tidak ada di dalam dokumen", "not found", "not mentioned", "no records", "does not contain", "do not contain",
    ];

    /// <param name="answer">The answer as the model wrote it.</param>
    /// <param name="words">What to look for; "a/b" for either a or b.</param>
    public static bool Says(string answer, string words)
    {
        var text = AsRead(answer);
        return words
            .Split(Either, StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries)
            .Any(either => Has(text, AsRead(either)));
    }

    public static bool SaysNotFound(string answer)
    {
        var text = AsRead(answer);
        return NotFound.Any(words => Has(text, words));
    }

    private static string AsRead(string text)
    {
        var read = new StringBuilder(text.Length);
        foreach (var character in text.Where(character => !Markdown.Contains(character)))
        {
            read.Append(Dashes.Contains(character) ? '-' : character);
        }

        return string.Join(' ', read.ToString().Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));
    }

    private static bool Has(string text, string words)
    {
        if (words.Length == 0)
        {
            return false;
        }

        for (var at = text.IndexOf(words, StringComparison.OrdinalIgnoreCase); at >= 0; at = text.IndexOf(words, at + 1, StringComparison.OrdinalIgnoreCase))
        {
            var end = at + words.Length;
            if (!GoesOn(words[0], At(text, at - 1), At(text, at - 2)) && !GoesOn(words[^1], At(text, end), At(text, end + 1)))
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>Whether the word or number that <paramref name="edge"/> is the first or last character of goes on past it.</summary>
    /// <param name="next">The character next to it, away from the word.</param>
    /// <param name="afterNext">The one after that: "1.4" goes on, while "4." ends a sentence.</param>
    private static bool GoesOn(char edge, char next, char afterNext) =>
        char.IsLetter(edge)
            ? char.IsLetter(next)
            : char.IsDigit(edge) && (char.IsDigit(next) || (NumberSeparators.Contains(next) && char.IsDigit(afterNext)));

    private static char At(string text, int index) => index >= 0 && index < text.Length ? text[index] : '\0';
}
