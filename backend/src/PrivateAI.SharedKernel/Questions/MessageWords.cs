namespace PrivateAI.SharedKernel.Questions;

/// <summary>
/// Words with which a message goes on from the question before it, or that say nothing about the data by themselves. They hold
/// for any data, in Indonesian and English, as users type them: "yng", "smua", "gimana".
/// </summary>
public static class MessageWords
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

    private static readonly HashSet<string> ChartWords = new(StringComparer.Ordinal)
    {
        "chart", "charts", "grafik", "diagram", "graph", "bagan", "pie", "pai", "lingkaran", "donut", "bar", "batang", "kolom", "histogram",
    };

    // How the answer is shown, or which part of it.
    private static readonly HashSet<string> FormWords = new(ChartWords, StringComparer.Ordinal)
    {
        "tabel", "table", "daftar", "list", "ringkasan", "rangkuman", "rekap", "summary", "detail", "detil", "rincian",
        "data", "nama", "jumlah", "total", "persen", "persentase", "rata",
    };

    private static readonly HashSet<string> AskingWords = new(StringComparer.Ordinal)
    {
        "siapa", "siapakah", "berapa", "berapakah", "apa", "apakah", "mana", "kapan", "banyak", "terbanyak", "sedikit",
        "who", "which", "what", "when", "how", "many",
    };

    // The answer is a name, a number or a list, and no chart.
    private static readonly HashSet<string> InWords = new(StringComparer.Ordinal)
    {
        "siapa", "siapakah", "berapa", "berapakah", "apa", "apakah", "mana", "kapan", "who", "which", "what", "when",
        "daftar", "list", "tabel", "table", "detail", "detil", "rincian",
    };

    // The answer names them one by one. Not "mana": "mana yang paling banyak?" may still be about the shelves that were counted.
    private static readonly HashSet<string> OneByOne = new(StringComparer.Ordinal)
    {
        "siapa", "siapakah", "who", "daftar", "list", "detail", "detil", "rincian",
    };

    // They ask politely, join words or only narrow what was said; none of them is about the data. With the ways they are shortened
    // in a chat, as a word that is not known counts as a condition, and the user is asked what was meant.
    private static readonly HashSet<string> Others = new(StringComparer.Ordinal)
    {
        "yang", "yng", "yg", "saja", "sja", "aja", "aj", "doang", "ada", "orang", "paling", "dalam", "dlm", "bentuk", "versi", "dengan", "dgn", "sebagai",
        "jadi", "jdi", "jd", "ke", "di", "dari", "dr", "untuk", "utk", "pada", "dan", "atau", "masih", "msh", "sudah", "sdh", "udah", "udh", "sedang",
        "akan", "selama", "lagi", "juga", "jg", "jga", "dulu", "dlu",
        Suffix, "the", "a", "in", "as", "of", "for", "only",
    };

    // What the user wants done, politely or not. Without them the question still says what it is about.
    private static readonly HashSet<string> Requests = new(StringComparer.Ordinal)
    {
        "bikin", "bikinin", "bikinkan", "buat", "buatin", "buatkan", "tampilkan", "tampilin", "tunjukkan", "tunjukin", "sebutkan", "kasih", "berikan",
        "jadikan", "jadiin", "ubah", "ganti", "pakai", "pake", "lihat", "liat", "saya", "aku", "kita", "mau", "minta", "ingin", "coba", "tolong", "dong",
        "donk", "ya", "sih", "nih", "deh", "cek", "cari", "carikan", "hitung", "hitungkan", "rangkum", "rangkumkan", "urutkan", "bisa",
        "kalau", "kalo", "klo", "bagaimana", "gimana", "me", "make", "show", "please",
    };

    private static readonly HashSet<string> Only = new(StringComparer.Ordinal) { "saja", "sja", "aja", "aj", "doang" };

    /// <summary>Whether the word only joins the message to the one before it: "terus", "lalu".</summary>
    public static bool IsLinking(string word) => Linking.Contains(word);

    public static bool IsEverything(string word) => EverythingWords.Contains(word);

    public static bool IsGrouping(string word) => GroupingWords.Contains(word);

    public static bool IsForm(string word) => FormWords.Contains(word);

    /// <summary>Whether the word asks for a chart: "grafik", "pie".</summary>
    public static bool IsChart(string word) => ChartWords.Contains(word);

    /// <summary>Whether the word asks for something, though not about which data: "siapa", "chart", "semua".</summary>
    public static bool Asks(string word) =>
        AskingWords.Contains(word) || FormWords.Contains(word) || EverythingWords.Contains(word) || GroupingWords.Contains(word);

    /// <summary>Whether the word asks for an answer in words, not a chart: "siapa", "mana", "daftar".</summary>
    public static bool AsksInWords(string word) => InWords.Contains(word);

    /// <summary>Whether the word asks for the people or things themselves, not how many there are: "siapa", "daftar".</summary>
    public static bool AsksOneByOne(string word) => OneByOne.Contains(word);

    /// <summary>Whether the word names neither data nor a condition.</summary>
    public static bool SaysNothing(string word) => Others.Contains(word) || Requests.Contains(word) || Asks(word);

    /// <summary>
    /// What a question is about, without what it asks for: "pesanan rak R-07 yang tertunda" of "pie pesanan rak R-07 yang tertunda
    /// per pemasok" and of "pesanan rak R-07 mana saja yang tertunda?".
    /// </summary>
    public static string WithoutAsking(IReadOnlyList<string> words)
    {
        ArgumentNullException.ThrowIfNull(words);

        var kept = new List<string>();
        for (var index = 0; index < words.Count; index++)
        {
            var word = words[index].ToLowerInvariant();
            if (IsGrouping(word))
            {
                index++; // and what it counts by
            }
            else if (AskingWords.Contains(word))
            {
                index += index + 1 < words.Count && Only.Contains(words[index + 1].ToLowerInvariant()) ? 1 : 0; // "siapa saja"
            }
            else if (!FormWords.Contains(WithoutSuffix(word)) && !Requests.Contains(word))
            {
                kept.Add(words[index]);
            }
        }

        return string.Join(' ', kept);
    }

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

    /// <summary>The word without "-nya" at its end; "nya" by itself stays.</summary>
    public static string WithoutSuffix(string word)
    {
        ArgumentNullException.ThrowIfNull(word);

        return word.Length > Suffix.Length && word.EndsWith(Suffix, StringComparison.Ordinal) ? word[..^Suffix.Length] : word;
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
            else if (WithoutSuffix(word) is var stem && stem != word)
            {
                yield return stem;
            }
        }
    }
}
