namespace PrivateAI.Sources.Querying;

/// <summary>
/// Words with which a message goes on from the question before it, or that say nothing about the data by themselves. They hold
/// for any data, in Indonesian and English, as users type them: "yng", "smua", "gimana".
/// </summary>
internal static class MessageWords
{
    /// <summary>"-nya" written as a word of its own: "chart nya".</summary>
    public const string Suffix = "nya";

    // How a message starts that says nothing by itself.
    private static readonly HashSet<string> Continuations = new(StringComparer.Ordinal)
    {
        "yang", "yng", "yg", "kalau", "kalo", "klo", "klu", "bagaimana dengan", "bagaimana kalau", "gimana dengan", "gimana kalau",
        "gimana kalo", "maksudnya", "mksdnya", "mksudnya", "maksud saya", "what about", "how about",
    };

    // They may come before any of the others: "terus yang tertunda?".
    private static readonly HashSet<string> Linking = new(StringComparer.Ordinal) { "dan", "lalu", "terus", "trus", "and", "then" };

    // They point at what an earlier question was about: "pesanan tersebut".
    private static readonly HashSet<string> PointingBack = new(StringComparer.Ordinal)
    {
        "itu", "tersebut", "tsb", "tadi", "barusan", "mereka", "those", "them", "these",
    };

    private static readonly HashSet<string> PartsOfTheDay = new(StringComparer.Ordinal) { "pagi", "siang", "sore", "malam" };

    private static readonly HashSet<string> EverythingWords = new(StringComparer.Ordinal)
    {
        "semua", "smua", "semuanya", "smuanya", "seluruh", "seluruhnya", "all",
    };

    private static readonly HashSet<string> GroupingWords = new(StringComparer.Ordinal)
    {
        "per", "tiap", "setiap", "berdasarkan", "bedasarkan", "berdasar", "menurut", "by",
    };

    // How the answer is shown, or which part of it.
    private static readonly HashSet<string> FormWords = new(StringComparer.Ordinal)
    {
        "chart", "charts", "grafik", "diagram", "graph", "bagan", "pie", "pai", "lingkaran", "donut", "bar", "batang", "kolom",
        "histogram", "tabel", "table", "daftar", "list", "ringkasan", "rangkuman", "rekap", "summary", "detail", "detil", "rincian",
        "data", "nama", "jumlah", "total", "persen", "persentase", "rata",
    };

    private static readonly HashSet<string> AskingWords = new(StringComparer.Ordinal)
    {
        "siapa", "siapakah", "berapa", "berapakah", "apa", "apakah", "mana", "kapan", "banyak", "terbanyak", "sedikit",
        "who", "which", "what", "when", "how", "many",
    };

    // They ask politely, join words or only narrow what was said; none of them is about the data.
    private static readonly HashSet<string> Others = new(StringComparer.Ordinal)
    {
        "yang", "yng", "yg", "saja", "aja", "doang", "ada", "orang", "paling", "bikin", "bikinin", "bikinkan", "buat", "buatin", "buatkan",
        "tampilkan", "tampilin", "tunjukkan", "tunjukin", "sebutkan", "kasih", "berikan", "jadikan", "jadiin", "ubah", "ganti", "pakai",
        "pake", "lihat", "liat", "dalam", "dlm", "bentuk", "versi", "dengan", "dgn", "sebagai", "jadi", "ke", "di", "dari", "untuk", "utk",
        "pada", "dan", "atau", "saya", "aku", "kita", "mau", "minta", "ingin", "coba", "tolong", "dong", "donk", "ya", "sih", "nih", "deh",
        "lagi", "juga", "jg", "bisa", "kalau", "kalo", "klo", "bagaimana", "gimana", Suffix, "the", "a", "in", "as", "me", "make", "show", "please", "of", "for", "only",
    };

    public static bool IsEverything(string word) => EverythingWords.Contains(word);

    public static bool IsGrouping(string word) => GroupingWords.Contains(word);

    public static bool IsForm(string word) => FormWords.Contains(word);

    /// <summary>Whether the word asks for something, though not about which data: "siapa", "chart", "semua".</summary>
    public static bool Asks(string word) =>
        AskingWords.Contains(word) || FormWords.Contains(word) || EverythingWords.Contains(word) || GroupingWords.Contains(word);

    /// <summary>Whether the word names neither data nor a condition.</summary>
    public static bool SaysNothing(string word) => Others.Contains(word) || Asks(word);

    /// <summary>Whether the message starts in a way that says nothing by itself: "kalau", "yang", "bagaimana dengan".</summary>
    public static bool StartsAsContinuation(QuestionText message)
    {
        ArgumentNullException.ThrowIfNull(message);

        var words = message.Words.SkipWhile(Linking.Contains).Take(2).ToList();
        return words.Count > 0 && (Continuations.Contains(words[0]) || Continuations.Contains(string.Join(' ', words)));
    }

    /// <summary>Whether a word points at what was asked before; not "apa itu ...", which asks what something is, or "tadi pagi".</summary>
    public static bool PointsBack(QuestionText message)
    {
        ArgumentNullException.ThrowIfNull(message);

        return Enumerable.Range(0, message.Length).Any(index =>
            PointingBack.Contains(message[index])
            && !(message[index] == "itu" && index > 0 && message[index - 1] == "apa")
            && !(message[index] == "tadi" && index + 1 < message.Length && PartsOfTheDay.Contains(message[index + 1])));
    }

    /// <summary>The words that end in "-nya", without it: "chartnya", "chart-nya" and "chart nya" are all "chart".</summary>
    public static IEnumerable<string> WithSuffix(QuestionText message)
    {
        ArgumentNullException.ThrowIfNull(message);

        for (var index = 0; index < message.Length; index++)
        {
            var word = message[index];
            if (word == Suffix && index > 0)
            {
                yield return message[index - 1];
            }
            else if (word.Length > Suffix.Length && word.EndsWith(Suffix, StringComparison.Ordinal))
            {
                yield return word[..^Suffix.Length];
            }
        }
    }
}
