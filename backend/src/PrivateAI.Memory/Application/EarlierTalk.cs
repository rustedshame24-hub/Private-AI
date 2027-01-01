using System.Text.RegularExpressions;
using PrivateAI.SharedKernel.Questions;

namespace PrivateAI.Memory.Application;

/// <summary>Reads from the words of a message whether it is about an earlier conversation, and about what.</summary>
/// <remarks>
/// It goes by who did something and when, and not by what they did: "yang pernah kamu ajarin", "dulu kita hitung". A list of verbs
/// was tried first and missed 7 of 20 questions that were written without looking at it.
/// </remarks>
internal static partial class EarlierTalk
{
    private static readonly HashSet<string> We = new(StringComparer.Ordinal) { "kita", "kami", "we" };

    private static readonly HashSet<string> You = new(StringComparer.Ordinal) { "kamu", "km", "kmu", "anda", "lu", "elu", "you" };

    private static readonly HashSet<string> I = new(StringComparer.Ordinal) { "aku", "ak", "saya", "sya", "gue", "gua", "gw", "i" };

    private static readonly QuestionText[] Past =
    [
        .. new[]
        {
            "kemarin", "kemaren", "kmrn", "kmren", "pernah", "prnah", "waktu itu", "wktu itu", "waktu lalu", "tempo hari", "hari lalu", "minggu lalu",
            "minggu kemarin", "bulan lalu", "bulan kemarin", "tahun lalu", "tahun kemarin", "terakhir kali", "yesterday", "last time", "last week", "last month",
            Before, "dlu", "dulunya",
        }.Select(phrase => new QuestionText(phrase)),
    ];

    /// <summary>Also "first", when it comes after: "coba kamu cek dulu".</summary>
    private const string Before = "dulu";

    private const string Finally = "akhirnya";

    // What two people do who talk.
    private static readonly HashSet<string> Talking = new(StringComparer.Ordinal)
    {
        "bahas", "membahas", "bahasin", "dibahas", "obrolin", "ngobrol", "ngobrolin", "mengobrol", "diskusi", "diskusikan", "diskusiin", "didiskusikan", "berdiskusi", "omongin",
        "ngomongin", "bicarakan", "bicarain", "dibicarakan", "membicarakan", "discuss", "discussed", "talked",
    };

    private static readonly HashSet<string> Talks = new(StringComparer.Ordinal) { "percakapan", "percakapannya", "obrolan", "obrolannya", "chat", "conversation" };

    private static readonly HashSet<string> Earlier = new(StringComparer.Ordinal) { "kita", "kami", "sebelumnya", "lama", "terakhir", "our" };

    // What the user does who tells or asks the assistant something.
    private static readonly HashSet<string> Telling = new(StringComparer.Ordinal)
    {
        "cerita", "ceritakan", "ceritain", "bilang", "bilangin", "sebut", "sebutkan", "sebutin", "tanya", "nanya", "tanyakan", "tanyain", "nanyain", "ngeluh", "keluhkan",
        "curhat", "told", "asked", "said", "mentioned",
    };

    // What the assistant gave: "saranmu", "katamu".
    private static readonly HashSet<string> Given = new(StringComparer.Ordinal)
    {
        "saran", "kata", "jawaban", "penjelasan", "solusi", "cara", "ide", "usul", "usulan", "rekomendasi", "contoh", "hitungan", "pilihan",
    };

    // Between who and what they did: "kita SEMPAT bahas". Not "kita MAU bahas".
    private static readonly HashSet<string> Did = new(StringComparer.Ordinal) { "sempat", "sempet", "sudah", "sdh", "udah", "udh", "juga", "jg", "lagi" };

    // People talk there too, and the assistant was not there.
    private static readonly HashSet<string> Meetings = new(StringComparer.Ordinal) { "rapat", "meeting", "briefing" };

    private static readonly HashSet<string> At = new(StringComparer.Ordinal) { "di", "saat", "pas", "waktu", "dalam", "at", "in", "during" };

    // They only hold the question together, or ask for what was said without saying about what.
    private static readonly HashSet<string> Around = new(StringComparer.Ordinal)
    {
        "soal", "tentang", "ttg", "mengenai", "itu", "ini", "jadinya", "buka", "ringkas", "ulang", "kan", "kah", "nggak", "ga", "gak", "ingat", "inget", "sempat", "sempet",
        "sebelumnya", "hasilnya", "isinya", "intinya", "kesimpulannya", "jawabannya", "daftarnya", "sarankan", "saranin", "nyaranin", "menyarankan", "rekomendasikan",
        "rekomendasiin", "rekomendasi", "jelaskan", "jelasin", "ajarin", "ajarkan", "pilih", "putuskan", "putusin", "diputuskan", "sepakati", "jawab", "about", "did", Finally,
    };

    /// <summary>"Katamu", "kata kamu": only of something that was said.</summary>
    private const string Words = "kata";

    private const string Mine = "ku";
    private const string Yours = "mu";
    private const string Which = "yang";

    /// <summary>Between what was done and when: "yang kamu KASIH kemarin".</summary>
    private const int MaxWordsBetween = 1;

    /// <summary>A word with "-mu" that is shorter is a word of its own: "kamu", "tamu", "ilmu".</summary>
    private const int MinLettersOfYours = 5;

    /// <returns>
    /// <c>true</c> when the words leave no doubt, <c>null</c> when they may also be about something else, as "kemarin kita kirim berapa
    /// truk?", and <c>false</c> when there is nothing in them that refers.
    /// </returns>
    public static bool? IsMeantBy(string message)
    {
        ArgumentNullException.ThrowIfNull(message);

        var words = new QuestionText(message).Words.ToList();
        var times = Times(words);
        if (Enumerable.Range(0, words.Count).Where(index => IsClear(words, index, times)).Select(index => (int?)index).FirstOrDefault() is { } who)
        {
            return IsAtMeeting(words, who) ? null : true;
        }

        var hasPerson = words.Any(word => We.Contains(word) || You.Contains(word) || I.Contains(word) || IsMine(word) || IsYours(word));
        var isPast = times.Count > 0 || words.Contains(Finally);
        var talks = words.Any(word => Talking.Contains(word) || Talks.Contains(word));
        return (hasPerson && isPast) || (talks && (hasPerson || isPast)) ? null : false;
    }

    /// <summary>What was talked about, in the user's words; empty when the message does not say.</summary>
    public static string TopicOf(string message)
    {
        ArgumentNullException.ThrowIfNull(message);

        var words = Word().Matches(message).Select(word => word.Value).ToList();
        var times = Times([.. words.Select(word => word.ToLowerInvariant())]);
        return string.Join(
            ' ', words.Where((word, index) => !times.Any(time => time.Holds(index)) && !RefersOrAsks(word.ToLowerInvariant())));
    }

    /// <summary>Whether somebody did something in the past that only happens in a conversation, starting at this word.</summary>
    private static bool IsClear(List<string> words, int index, List<Time> times)
    {
        var word = words[index];
        if (Talks.Contains(word))
        {
            return index + 1 < words.Count && (Earlier.Contains(words[index + 1]) || times.Any(time => time.Start == index + 1));
        }

        if ((word == $"{Words}{Yours}" || (You.Contains(word) && index > 0 && words[index - 1] == Words)) && times.Count > 0)
        {
            return true;
        }

        if (You.Contains(word) || (IsYours(word) && Given.Contains(word[..^Yours.Length])))
        {
            return times.Any(time => time.IsNear(index, index));
        }

        if (word.StartsWith(Mine, StringComparison.Ordinal) && Telling.Contains(word[Mine.Length..]))
        {
            return times.Any(time => time.IsNear(index, index));
        }

        var does = We.Contains(word) ? Talking : I.Contains(word) ? Telling : null;
        var verb = index + 1;
        while (verb < words.Count && (Did.Contains(words[verb]) || times.Any(time => time.Holds(verb))))
        {
            verb++;
        }

        return verb < words.Count
            && does?.Contains(words[verb]) == true
            && ((index > 0 && words[index - 1] == Which) || times.Any(time => time.IsNear(index, verb)));
    }

    /// <summary>"Rapat kemarin kita bahas apa?" and "yang kita bahas di rapat", but not "kita bahas catatan rapat vendor".</summary>
    private static bool IsAtMeeting(List<string> words, int who) =>
        Enumerable.Range(0, words.Count).Any(index => Meetings.Contains(words[index]) && (index < who || At.Contains(words[index - 1])));

    private static bool IsMine(string word) => word.StartsWith(Mine, StringComparison.Ordinal) && (Telling.Contains(word[Mine.Length..]) || Around.Contains(word[Mine.Length..]));

    private static bool IsYours(string word) => word.Length >= MinLettersOfYours && word.EndsWith(Yours, StringComparison.Ordinal);

    private static List<Time> Times(List<string> words) =>
    [
        .. Enumerable.Range(0, words.Count).SelectMany(index => Past
            .Where(phrase => index + phrase.Length <= words.Count && Enumerable.Range(0, phrase.Length).All(offset => words[index + offset] == phrase[offset]))
            .Select(phrase => new Time(index, index + phrase.Length, MayFollow: phrase[0] is not (Before or "dlu")))),
    ];

    private static bool RefersOrAsks(string word) =>
        Talking.Contains(word) || Talks.Contains(word) || Telling.Contains(word) || We.Contains(word) || You.Contains(word) || I.Contains(word) || Around.Contains(word)
        || IsMine(word) || Given.Contains(MessageWords.WithoutSuffix(word)) || (IsYours(word) && Given.Contains(word[..^Yours.Length])) || MessageWords.SaysNothing(word);

    /// <summary>A code stays one word: "M-17".</summary>
    [GeneratedRegex(@"[\p{L}\p{Nd}]+(?:-[\p{L}\p{Nd}]+)*")]
    private static partial Regex Word();

    /// <summary>Where a message says when.</summary>
    /// <param name="End">The word after it.</param>
    /// <param name="MayFollow">Whether it also says when after what was done.</param>
    private sealed record Time(int Start, int End, bool MayFollow)
    {
        public bool Holds(int index) => index >= Start && index < End;

        /// <summary>Whether it belongs to what the words from <paramref name="first"/> to <paramref name="last"/> say.</summary>
        public bool IsNear(int first, int last) =>
            End <= first ? first - End <= MaxWordsBetween
            : Start > last ? MayFollow && Start - last - 1 <= MaxWordsBetween
            : true;
    }
}
