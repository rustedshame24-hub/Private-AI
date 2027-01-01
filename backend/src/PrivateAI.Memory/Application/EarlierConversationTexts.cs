using PrivateAI.Chat.Contracts;
using PrivateAI.SharedKernel.Chat;

namespace PrivateAI.Memory.Application;

/// <summary>What the application says itself about earlier conversations, without the model.</summary>
internal static class EarlierConversationTexts
{
    public const string NotFound =
        "Percakapan tentang itu tidak ditemukan. Coba sebut topiknya dengan kata lain, atau cari di daftar percakapan.";

    public const string TooLong = "Pesannya terlalu panjang untuk dicari di percakapan lama. Tulis topiknya saja.";

    /// <summary>
    /// Names the questions when everything that was found was answered by a system or a document. <c>null</c> when something was
    /// said that the model can answer from.
    /// </summary>
    public static WrittenAnswer? AskedElsewhere(IReadOnlyList<FoundConversation> found, TimeProvider clock)
    {
        ArgumentNullException.ThrowIfNull(found);

        var asked = new List<(FoundConversation Match, ExchangeRead Exchange)>();
        foreach (var match in found)
        {
            foreach (var hit in match.Hits.Take(match.Near))
            {
                if (match.Conversation.Exchanges.FirstOrDefault(exchange => exchange.Sequence == hit.Sequence) is not { AnsweredFrom: not null } exchange)
                {
                    return null;
                }

                asked.Add((match, exchange));
            }
        }

        // The closest question of each conversation is enough to recognise it by.
        var lines = asked
            .DistinctBy(question => question.Match)
            .Select((question, index) =>
                $"- {ConversationExcerpts.Day(question.Exchange.AskedAt, clock)}, dijawab dari {question.Exchange.AnsweredFrom}: " +
                $"\"{ConversationExcerpts.Short(question.Exchange.Question)}\" [{index + 1}]");
        return new WrittenAnswer(
            $"Itu pernah ditanyakan:\n\n{string.Join('\n', lines)}\n\n" +
            "Jawabannya tidak diambil dari percakapan lama, karena datanya bisa sudah berubah. Tanyakan lagi untuk data terbaru.",
            IsFound: true)
        {
            Conversations = [.. found.Select((match, index) => ConversationExcerpts.Reference(match, index + 1))],
        };
    }

    public static WrittenAnswer Latest(IReadOnlyList<LatestConversation> latest, TimeProvider clock)
    {
        ArgumentNullException.ThrowIfNull(latest);

        return latest.Count == 0
            ? new WrittenAnswer("Belum ada percakapan lain.", IsFound: false) { Conversations = [] }
            : new WrittenAnswer(
                "Ini percakapan terakhirmu:\n\n" +
                string.Join('\n', latest.Select((conversation, index) => $"- {ConversationExcerpts.Day(conversation.LastMessageAt, clock)}: {conversation.Title} [{index + 1}]")),
                IsFound: true)
            {
                Conversations = [.. latest.Select((conversation, index) => new EarlierConversation(index + 1, conversation.ConversationId, conversation.Title, conversation.LastMessageAt))],
            };
    }
}
