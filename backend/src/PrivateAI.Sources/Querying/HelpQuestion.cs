namespace PrivateAI.Sources.Querying;

/// <summary>
/// Whether a message only asks what can be asked or drawn: "ada pilihan chart apa aja?", "kamu bisa apa?". Every word must
/// be in a closed list, so one name, date, status or other word is enough to make it a question about the data.
/// </summary>
/// <remarks>
/// Measured with llama3.1:8b: after an answer about K-002, "ada pilihan chart apa aja?" was rewritten into a request for
/// that employee's attendance, although the instructions forbid it, and the answer showed clock times nobody asked for.
/// </remarks>
internal static class HelpQuestion
{
    // Without one of these the user wants something done: "bikin chart" and "bisa bikin chart?" ask for a chart of the data.
    private static readonly HashSet<string> AsksWhich = new(StringComparer.Ordinal)
    {
        "apa", "apaan", "pilihan", "pilihannya", "opsi", "opsinya", "what", "which", "options",
    };

    // Without one of these it is about the earlier answer: "ada apa aja?", "yang mana aja?".
    private static readonly HashSet<string> Offered = new(StringComparer.Ordinal)
    {
        "chart", "charts", "chartnya", "grafik", "grafiknya", "diagram", "diagramnya", "graph", "graphs",
        "pilihan", "pilihannya", "opsi", "opsinya", "options", "fitur", "fiturnya", "features",
        "bisa", "bs", "can", "bantuan", "help",
    };

    private static readonly HashSet<string> Others = new(StringComparer.Ordinal)
    {
        "ada", "aja", "saja", "sajakah", "yang", "yng", "yg", "ya", "yah", "dong", "sih", "nih", "di", "sini", "disini", "tersedia",
        "jenis", "macam", "tipe", "kamu", "anda", "saya", "aku", "kita",
        "tanya", "nanya", "tanyakan", "ditanya", "ditanyakan", "bertanya", "bikin", "dibikin", "buat", "buatkan", "dibuat", "dibuatkan",
        "membuat", "tampilkan", "ditampilkan", "lakukan", "dilakukan", "bantu", "dibantu",
        "the", "are", "is", "there", "you", "i", "me", "do", "ask", "make", "draw", "available", "kinds", "types", "of",
    };

    public static bool Is(string message)
    {
        ArgumentNullException.ThrowIfNull(message);

        var words = new QuestionText(message).Words.ToList();
        return words.Any(AsksWhich.Contains)
            && words.Any(Offered.Contains)
            && words.All(word => AsksWhich.Contains(word) || Offered.Contains(word) || Others.Contains(word));
    }
}
