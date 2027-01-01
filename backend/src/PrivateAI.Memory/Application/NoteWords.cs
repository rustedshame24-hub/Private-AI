using PrivateAI.Memory.Domain;
using PrivateAI.SharedKernel.Questions;

namespace PrivateAI.Memory.Application;

/// <summary>Guesses from its words what kind of note something is. The user can change it on the page.</summary>
internal static class NoteWords
{
    // What only an answer has.
    private static readonly HashSet<string> Answering = new(StringComparer.Ordinal)
    {
        "jawab", "jawaban", "jawabannya", "jawabanmu", "menjawab", "dijawab", "penjelasan", "penjelasannya", "emoji", "emotikon", "basa", "answer", "answers",
    };

    // "Tanggung jawab" is about work.
    private static readonly HashSet<string> Responsible = new(StringComparer.Ordinal) { "tanggung", "bertanggung", "penanggung", "pertanggung" };

    // What is asked of the assistant ("panggil aku Ardi"), or what the user does themselves ("aku belajar bahasa Jepang").
    private static readonly HashSet<string> Speaking = new(StringComparer.Ordinal)
    {
        "balas", "balasan", "balasannya", "jelaskan", "jelasin", "panggil", "dipanggil", "panggilan", "sapa", "bahasa", "reply", "replies", "call",
    };

    private static readonly HashSet<string> Self = new(StringComparer.Ordinal) { "aku", "saya", "sya", "gue", "gua", "gw", "kami", "kita", "i", "we" };

    private static readonly HashSet<string> Wanting = new(StringComparer.Ordinal) { "suka", "mau", "ingin", "pengen", "pingin", "prefer", "want", "like" };

    private static readonly HashSet<string> Rules = new(StringComparer.Ordinal) { "selalu", "jangan", "always", "never" };

    private static readonly HashSet<string> Choosing = new(StringComparer.Ordinal)
    {
        "pilih", "memilih", "dipilih", "pilihan", "putuskan", "memutuskan", "diputuskan", "keputusan", "putusin", "sepakat", "sepakati", "disepakati", "jadinya", "akhirnya", "batal", "chose", "decided",
    };

    public static NoteKind KindOf(string text)
    {
        ArgumentNullException.ThrowIfNull(text);

        var words = new QuestionText(text).Words.ToList();
        return IsAboutAnswers(words) ? NoteKind.Preference
            : words.Any(Choosing.Contains) ? NoteKind.Decision
            : NoteKind.Context;
    }

    private static bool IsAboutAnswers(List<string> words) =>
        words.Count > 0
        && (Rules.Contains(words[0])
            || words.Where((word, index) => Answering.Contains(word) && (index == 0 || !Responsible.Contains(words[index - 1]))).Any()
            || (words.Any(Speaking.Contains) && (!Self.Contains(words[0]) || words.Any(Wanting.Contains))));
}
