using PrivateAI.SharedKernel.Chat;
using PrivateAI.SharedKernel.Questions;

namespace PrivateAI.Chat.Application.Sources;

/// <summary>
/// Reads from the words of a message whether it goes on from a question that was answered from the documents. A connector file
/// says which words are about its data; documents can be about anything, so what counts is how many words say what the message
/// is about.
/// </summary>
/// <remarks>
/// Measured with bge-m3 on made-up factory documents: a follow-up is found together with the question before it (24 of 24, alone
/// 10 of 24), and a question of its own alone (12 of 12 first, together with the one before it 6 of 12).
/// </remarks>
internal static class DocumentFollowUps
{
    /// <summary>With more words that say what it is about, a message has a topic of its own: "kalau alarm kebakaran bunyi harus ngapain?".</summary>
    private const int MaxTopicWords = 2;

    // They ask, but do not say about what.
    private static readonly HashSet<string> Asking = new(StringComparer.Ordinal)
    {
        "brp", "bagaimana", "gimana", "gmn", "kenapa", "mengapa", "dimana", "kemana", "ngapain", "bisa", "boleh", "harus",
        "perlu", "wajib", "how", "about", "why", "where",
    };

    private static readonly HashSet<string> Measures = new(StringComparer.Ordinal)
    {
        "lama", "jam", "menit", "detik", "hari", "minggu", "bulan", "tahun", "kali", "sekali", "maksimal", "minimal", "cara",
    };

    // They end in "-nya" but do not point at anything: "sebaiknya", "artinya".
    private static readonly HashSet<string> NotPointing = new(StringComparer.Ordinal)
    {
        "hanya", "tanya", "punya", "artinya", "biasanya", "misalnya", "sebaiknya", "seharusnya", "sebenarnya", "akhirnya", "kayaknya",
        "sepertinya",
    };

    private static readonly HashSet<string> Thanks = new(StringComparer.Ordinal)
    {
        "makasih", "makasi", "mksh", "terimakasih", "trims", "thanks", "thank", "thx",
    };

    private static readonly QuestionText ThankYou = new("terima kasih");

    public static QuestionRelation Relate(string message)
    {
        ArgumentNullException.ThrowIfNull(message);

        var text = new QuestionText(message);
        if (HelpQuestion.Is(message) || EndsTheTopic(text))
        {
            return QuestionRelation.New;
        }

        if (MessageWords.PointsBack(text))
        {
            return QuestionRelation.FollowUp;
        }

        var topicWords = text.Words.Count(IsAboutSomething);
        if (topicWords > MaxTopicWords || (topicWords > 0 && AsksWhatSomethingIs(text)))
        {
            return QuestionRelation.New;
        }

        var hasCode = text.Words.Any(word => word.Any(char.IsDigit));
        var asks = text.Words.Any(word => MessageWords.Asks(word) || Asking.Contains(word));
        if (MessageWords.StartsAsContinuation(text) || (!hasCode && text.Words.Any(PointsWithSuffix)) || (topicWords == 0 && asks))
        {
            return QuestionRelation.FollowUp;
        }

        // "Siapa yang memperbaiki?" goes on, "cuti berapa hari?" may not: one word is too little to tell.
        return topicWords == 1 && asks && !hasCode ? QuestionRelation.Unclear : QuestionRelation.New;
    }

    /// <summary>Thanks, or asks for a chart, which documents have none of: "bikin pie" is about the data before.</summary>
    private static bool EndsTheTopic(QuestionText text) =>
        text.Words.Any(word => Thanks.Contains(word) || MessageWords.IsChart(MessageWords.WithoutSuffix(word))) || text.Holds(ThankYou);

    /// <summary>"Apa itu LOTO?"</summary>
    private static bool AsksWhatSomethingIs(QuestionText text) =>
        Enumerable.Range(1, Math.Max(0, text.Length - 1)).Any(index => text[index] == "itu" && text[index - 1] == "apa");

    private static bool PointsWithSuffix(string word) =>
        word == MessageWords.Suffix || (MessageWords.WithoutSuffix(word) != word && !NotPointing.Contains(word));

    /// <summary>Whether the word says what the message is about. A code does not: "M-08 berapa?" asks the same of another machine.</summary>
    private static bool IsAboutSomething(string word) =>
        !word.Any(char.IsDigit) && !NotPointing.Contains(word) && !SaysNothing(word) && !SaysNothing(MessageWords.WithoutSuffix(word));

    private static bool SaysNothing(string word) =>
        MessageWords.SaysNothing(word) || MessageWords.IsLinking(word) || Asking.Contains(word) || Measures.Contains(word);
}
