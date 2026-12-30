namespace PrivateAI.SharedKernel.Questions;

/// <summary>
/// Whether a message only greets, thanks or agrees: "halo", "oke makasih ya". Every word must be in a closed list, so one
/// other word is enough to make it a question.
/// </summary>
public static class SmallTalk
{
    private static readonly HashSet<string> Thanks = new(StringComparer.Ordinal)
    {
        "makasih", "makasi", "mksh", "terimakasih", "trims", "thanks", "thank", "thx",
    };

    private static readonly HashSet<string> Greetings = new(StringComparer.Ordinal)
    {
        "halo", "hallo", "hai", "hi", "hello", "hey", "hei", "assalamualaikum", "permisi", "selamat", "met",
    };

    private static readonly HashSet<string> Agreeing = new(StringComparer.Ordinal)
    {
        "oke", "ok", "okay", "okey", "sip", "siap", "baik", "baiklah", "mantap", "mantab", "bagus",
    };

    private static readonly HashSet<string> Others = new(StringComparer.Ordinal)
    {
        "terima", "kasih", "ya", "yah", "yaa", "banyak", "banget", "sekali", "atas", "infonya", "bantuannya", "jawabannya", "penjelasannya",
        "pak", "bu", "mas", "mbak", "kak", "bang", "semua", "semuanya", "dong", "deh", "you", "there", "so", "much", "very",
    };

    private static readonly HashSet<string> PartsOfTheDay = new(StringComparer.Ordinal) { "pagi", "siang", "sore", "malam" };

    private static readonly QuestionText ThankYou = new("terima kasih");

    public static bool Is(string message)
    {
        ArgumentNullException.ThrowIfNull(message);

        var text = new QuestionText(message);
        return text.Length > 0
            && (SaysThanks(text) || text.Words.Any(word => Greetings.Contains(word) || Agreeing.Contains(word)) || GreetsByTheTimeOfDay(text))
            && text.Words.All(word =>
                Thanks.Contains(word) || Greetings.Contains(word) || Agreeing.Contains(word) || Others.Contains(word) || PartsOfTheDay.Contains(word));
    }

    /// <summary>Whether it thanks somewhere, whatever else it says.</summary>
    public static bool SaysThanks(QuestionText text)
    {
        ArgumentNullException.ThrowIfNull(text);

        return text.Words.Any(Thanks.Contains) || text.Holds(ThankYou);
    }

    /// <summary>"Pagi pak". Alone it may answer or continue a question: "malam?" after one about the morning shift.</summary>
    private static bool GreetsByTheTimeOfDay(QuestionText text) => text.Length > 1 && PartsOfTheDay.Contains(text[0]);
}
