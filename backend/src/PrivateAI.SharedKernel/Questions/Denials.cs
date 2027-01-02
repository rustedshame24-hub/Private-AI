namespace PrivateAI.SharedKernel.Questions;

/// <summary>Whether a message says that something is not wanted: "jangan pakai tabel", "bukan grafik pie".</summary>
public static class Denials
{
    private static readonly HashSet<string> Denying = new(StringComparer.Ordinal) { "jangan", "jgn", "jngan" };

    // What may stand between a denial and what it is about.
    private static readonly HashSet<string> Between =
        new(StringComparer.Ordinal) { "pakai", "pake", "pakek", "usah", "perlu", "mau", "dalam", "bentuk", "yang", "use", "a", "as" };

    /// <summary>Whether what stands at <paramref name="place"/> is denied by a word before it.</summary>
    /// <param name="isName">Words that may come between as well, such as "grafik" in "jangan grafik pie".</param>
    public static bool IsDenied(QuestionText words, int place, Func<string, bool>? isName = null)
    {
        ArgumentNullException.ThrowIfNull(words);

        var before = place - 1;
        while (before >= 0 && (Between.Contains(words[before]) || isName?.Invoke(words[before]) == true))
        {
            before--;
        }

        return before >= 0 && (words.IsNegation(before) || Denying.Contains(words[before]));
    }
}
