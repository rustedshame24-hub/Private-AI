using PrivateAI.Memory.Domain;
using PrivateAI.SharedKernel.Questions;

namespace PrivateAI.Memory.Application;

/// <summary>Guesses from its words what kind of note something is. The user can change it on the page.</summary>
internal static class NoteWords
{
    // What only an answer has, or how somebody is spoken to.
    private static readonly HashSet<string> Answering = new(StringComparer.Ordinal)
    {
        "jawab", "jawaban", "jawabannya", "jawabanmu", "menjawab", "dijawab", "balas", "balasan", "balasannya", "jelaskan", "jelasin", "penjelasan", "penjelasannya",
        "panggil", "panggilan", "sapa", "bahasa", "emoji", "emotikon", "basa", "answer", "answers", "reply", "replies", "call",
    };

    private static readonly HashSet<string> Rules = new(StringComparer.Ordinal) { "selalu", "jangan", "always", "never" };

    private static readonly HashSet<string> Choosing = new(StringComparer.Ordinal)
    {
        "pilih", "memilih", "dipilih", "pilihan", "putuskan", "memutuskan", "diputuskan", "keputusan", "putusin", "sepakat", "sepakati", "disepakati", "jadinya", "akhirnya", "batal", "chose", "decided",
    };

    public static NoteKind KindOf(string text)
    {
        ArgumentNullException.ThrowIfNull(text);

        var words = new QuestionText(text).Words.ToList();
        return words.Any(Answering.Contains) || (words.Count > 0 && Rules.Contains(words[0])) ? NoteKind.Preference
            : words.Any(Choosing.Contains) ? NoteKind.Decision
            : NoteKind.Context;
    }
}
