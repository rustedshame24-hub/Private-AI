using System.Text;
using System.Text.RegularExpressions;
using PrivateAI.Domain.Conversations;

namespace PrivateAI.Application.Chat;

/// <summary>
/// Turns a follow-up such as "bikin pie" into a question that stands on its own, such as "bikin pie absensi K-002
/// tanggal 1 sampai 5 Desember 2026" ("query rewriting"), so that the rounds with tools get that question alone.
/// </summary>
/// <remarks>
/// Measured with llama3.1:8b and the whole history in the tool round: after "absensi K-002 tanggal 1 sampai 5
/// Desember 2026", "bikin pie" drew everyone for this month, and the answer round took K-002's numbers from the
/// earlier answer, so the text contradicted the chart (3 of 3). "kalau Produksi?" after a question about Gudang on
/// 7 December looked up today instead.
/// </remarks>
internal static partial class FollowUpQuestion
{
    /// <summary>
    /// The user's earlier questions the follow-up is rewritten from, and how much of each. Who and when are in the
    /// user's own questions; the model's answers are left out, as a wrong one then spread to every later question:
    /// measured with qwen3:8b, one answer "... di departemen Gudang" made four later questions about everyone count
    /// Gudang only (4 of 4). Three questions of 400 characters stay far below the context window.
    /// </summary>
    private const int MaxEarlierQuestions = 3;

    private const int MaxCharactersPerMessage = 400;

    /// <summary>
    /// Longer than this, the model answered or explained instead of rewriting; the message is used as written.
    /// A rewritten question only adds a name and some dates to the message.
    /// </summary>
    private const int MaxLength = 500;

    // The examples use values that are not in the data (K-123, Logistik, March 2025): measured, a small model copies
    // examples, and a copied value then shows in the quality test instead of passing unnoticed.
    private const string Instructions = """
        You rewrite the user's last message in a chat about employee attendance so that it can be understood without the conversation.
        - A question that asks who (siapa) or is about everyone (semua karyawan) stays about everyone: never add an employee or an employee number to it.
        - Otherwise, who (an employee, an employee number or a department) and when (dates or a period) are separate. If the last message does not say who, add who from the earlier messages. If it does not say when, add when from the earlier messages.
        - What the last message says itself is kept: a new name, department, month or date replaces the earlier one, and what it asks to count (tidak hadir, sakit, cuti, terlambat) stays in.
        - If it is not about attendance, for example thanks or a greeting, return it unchanged.
        - A question about what can be asked, or which charts or options there are, is not about the earlier data: return it unchanged.
        - Keep the user's language and words. Do not answer it, and add nothing else.
        Reply with the rewritten message only.
        Examples (earlier message / last message -> rewritten):
        - "absensi K-123 minggu lalu" / "buatkan grafiknya" -> "buatkan grafik absensi K-123 minggu lalu"
        - "data absensi K-123 Maret 2025" / "diagram lingkaran bulan Mei 2025 dong" -> "diagram lingkaran absensi K-123 bulan Mei 2025 dong"
        - "absensi departemen Logistik 3 Maret 2025" / "bagaimana dengan Keuangan?" -> "bagaimana absensi departemen Keuangan 3 Maret 2025?"
        - "pie absensi per departemen Maret 2025" / "maksudnya yang tidak hadir" -> "pie absensi per departemen yang tidak hadir Maret 2025"
        - "data absensi K-123 Maret 2025" / "siapa yang terlambat tanggal 4 Maret 2025?" -> "siapa yang terlambat tanggal 4 Maret 2025?"
        - "data absensi K-123 Maret 2025" / "oke makasih" -> "oke makasih"
        - "data absensi K-123 Maret 2025" / "bisa bikin grafik apa saja?" -> "bisa bikin grafik apa saja?"
        """;

    // Labels the model sometimes writes before the question.
    private static readonly string[] Labels =
        ["Rewritten message:", "Rewritten question:", "Standalone question:", "Pertanyaan:", "Pesan:", "Question:", "Message:"];

    private static readonly char[] Quotes = ['"', '\'', '`', '“', '”', '‘', '’'];

    /// <summary>True when the conversation has earlier messages besides the new one.</summary>
    public static bool IsNeeded(IReadOnlyList<Message> conversation) => conversation.Count > 1;

    /// <summary>
    /// The conversation without the exchanges of another answer source: a reply that used the knowledge base, or tools
    /// of which none is in <paramref name="toolNames"/>, is left out with its question. Measured with qwen3:8b (2 of 2):
    /// "bisa bikin summary jumlah karyawan bedasarkan masa kerja" (Karyawan) after "siapa aja yng tidak hadir bagian
    /// gudang bulan desember ?" (Absensi) was rewritten for Gudang, so only Gudang's employees were counted.
    /// Plain replies stay (a greeting, a question back), as does a question the model did not answer.
    /// </summary>
    /// <param name="toolNames">The tools of the answer source the new message is sent with.</param>
    public static IReadOnlyList<Message> SameSource(IReadOnlyList<Message> conversation, IReadOnlyCollection<string> toolNames)
    {
        ArgumentNullException.ThrowIfNull(conversation);
        ArgumentNullException.ThrowIfNull(toolNames);

        var kept = new List<Message>();
        for (var index = 0; index < conversation.Count - 1; index++)
        {
            if (conversation[index].Role != MessageRole.User)
            {
                continue;
            }

            var reply = conversation[index + 1].Role == MessageRole.Assistant ? conversation[index + 1] : null;
            if (reply is not null && FromAnotherSource(reply, toolNames))
            {
                continue;
            }

            kept.Add(conversation[index]);
            if (reply is not null)
            {
                kept.Add(reply);
            }
        }

        kept.Add(conversation[^1]);
        return kept;
    }

    private static bool FromAnotherSource(Message reply, IReadOnlyCollection<string> toolNames) =>
        reply.Sources is not null
        || reply.ToolCalls is { Count: > 0 } calls && !calls.Any(call => toolNames.Contains(call.Name));

    /// <summary>
    /// The request that rewrites the last message of <paramref name="conversation"/>: the user's earlier questions as
    /// one transcript, without the model's answers, so the model rewrites the message instead of answering it,
    /// without tools.
    /// </summary>
    public static ChatRequest Request(ChatRequest firstRound, IReadOnlyList<Message> conversation)
    {
        var transcript = new StringBuilder("Earlier messages:\n");
        foreach (var message in conversation.SkipLast(1).Where(message => message.Role == MessageRole.User).TakeLast(MaxEarlierQuestions))
        {
            var content = message.Content.Trim();
            transcript
                .Append("User: ")
                .AppendLine(content.Length > MaxCharactersPerMessage ? $"{content[..MaxCharactersPerMessage]}…" : content);
        }

        transcript.Append("\nLast message: ").Append(conversation[^1].Content.Trim());
        return firstRound.Continue([new ChatTurn(ChatRole.System, Instructions), new ChatTurn(ChatRole.User, transcript.ToString())], tools: null);
    }

    /// <summary>
    /// The rewritten question from the model's reply, or <paramref name="message"/> when the reply is no usable
    /// question: empty, far too long, or without a number, month or status the user wrote.
    /// </summary>
    public static string Read(string reply, string message)
    {
        var question = reply.Split('\n').Select(line => line.Trim()).FirstOrDefault(line => line.Length > 0) ?? string.Empty;
        foreach (var label in Labels.Where(label => question.StartsWith(label, StringComparison.OrdinalIgnoreCase)))
        {
            question = question[label.Length..].Trim();
        }

        question = question.Trim(Quotes).Trim();
        return question.Length == 0
            || reply.Trim().Length > MaxLength
            || !KeepsWhatTheUserWrote(message, question)
            || AddsAnEmployeeToAQuestionAboutWho(message, question)
                ? message
                : question;
    }

    /// <summary>
    /// A rewrite adds who and when; it never drops what the user wrote. Measured once each: "siapa yang cuti tanggal
    /// 10 sampai 11 Desember" came back with the earlier question's "tanggal 1 sampai 5"; "mksdnya per status
    /// kehadiran perdepartment yng tidak hadir" without "tidak hadir", so the chart counted the wrong days; and, with
    /// qwen3:8b, "kalau Produksi?" after a question about Gudang as "kalau Gudang?". So a capitalized word after the
    /// first (a department, a city, a name) must stay too.
    /// </summary>
    private static bool KeepsWhatTheUserWrote(string message, string question)
    {
        var kept = KeyWord().Matches(question).Select(match => match.Value).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var words = Word().Matches(question).Select(match => match.Value).ToHashSet(StringComparer.OrdinalIgnoreCase);
        return KeyWord().Matches(message).All(match => kept.Contains(match.Value))
            && CapitalWord().Matches(message).All(match => words.Contains(match.Value));
    }

    /// <summary>
    /// "siapa" asks about everyone, so an employee number from an earlier message must not be added. Measured with
    /// qwen3:8b (2 of 2): "siapa yang cuti tanggal 10 sampai 11 Desember" got K-002, and Dewi, who was on leave,
    /// was missed. A department or dates may still be added.
    /// </summary>
    private static bool AddsAnEmployeeToAQuestionAboutWho(string message, string question)
    {
        if (!Who().IsMatch(message))
        {
            return false;
        }

        var written = EmployeeNumber().Matches(message).Select(match => match.Value).ToHashSet(StringComparer.OrdinalIgnoreCase);
        return EmployeeNumber().Matches(question).Any(match => !written.Contains(match.Value));
    }

    [GeneratedRegex(@"\b(siapa|who)\b", RegexOptions.IgnoreCase)]
    private static partial Regex Who();

    // A word that starts with a capital letter, not at the start of the message.
    [GeneratedRegex(@"(?<=\s)\p{Lu}\p{L}{2,}\b")]
    private static partial Regex CapitalWord();

    [GeneratedRegex(@"\p{L}+")]
    private static partial Regex Word();

    // Letters and digits (K-002) or five digits or more (0098383); dates have at most four digits in a row.
    [GeneratedRegex(@"\b[a-z]+-?\d+\b|\b\d{5,}\b", RegexOptions.IgnoreCase)]
    private static partial Regex EmployeeNumber();

    // Numbers (days, years, employee numbers), month names (Indonesian and English) and the statuses asked about;
    // "tidak hadir" before "hadir", so that it is read as one.
    [GeneratedRegex(
        @"\d+|\b(januari|februari|maret|april|mei|juni|juli|agustus|september|oktober|november|desember|january|february|march|may|june|july|august|october|december|tidak hadir|tidak masuk|hadir|sakit|cuti|terlambat|telat)\b",
        RegexOptions.IgnoreCase)]
    private static partial Regex KeyWord();
}
