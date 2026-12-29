using PrivateAI.Chat.Domain;
using PrivateAI.SharedKernel.Tools;

namespace PrivateAI.Chat.Application;

/// <summary>
/// Turns a follow-up such as "bikin pie" into a question that stands on its own, such as "bikin pie pesanan B-002
/// tanggal 1 sampai 5 Desember 2026" ("query rewriting"), so that the rounds with tools get that question alone.
/// </summary>
/// <remarks>
/// Measured with llama3.1:8b and the whole history in the tool round: after a question about one person from 1 to
/// 5 December, "bikin pie" drew everyone for this month, and the answer round took that person's numbers from the
/// earlier answer, so the text contradicted the chart (3 of 3). "kalau Produksi?" after a question about Gudang on
/// 7 December looked up today instead.
/// The instructions are this frame with the part of the toolbox the reply uses (<see cref="FollowUpGuide"/>), and the
/// toolbox says what a rewrite got wrong (<see cref="IChatToolbox.RewriteProblems"/>): which words mean something
/// depends on the data, and nothing here knows the data.
/// </remarks>
internal static class FollowUpQuestion
{
    /// <summary>
    /// Longer than this, the model answered or explained instead of rewriting; the message is used as written.
    /// A rewritten question only adds a name and some dates to the message.
    /// </summary>
    private const int MaxLength = 500;

    // For a toolbox that brings none of its own. The code already knows that the message goes on from the earlier question, so the
    // model is only told to complete it. Measured with llama3.1:8b on 26 follow-ups, three asks each: 56 of 78 right while it was
    // still told to return a new question unchanged, as it then took "mana yang ...?" for one; 72 of 78 with these, when a
    // rewrite that lost a condition of the earlier question is asked for again (IQuestionReader.LostFromEarlier).
    private static readonly string[] GeneralRules =
    [
        "The last message goes on from the earlier question and leaves out what that already said. Write it as one complete question.",
        "Add what it leaves out: what is asked about, and every condition of the earlier question (a name, a code, a status, a category, a period).",
        "What the last message says itself is kept: a period or value it names replaces the earlier period or the earlier value of the same kind, and every other earlier condition stays.",
        "What the last message asks for replaces what the earlier question asked for: who, how many, which, a list, or another chart.",
    ];

    // About orders and shelves, with values no system has (R-99, Sentosa, March 2025): a small model copies examples, and
    // a copied value then shows. Each is one thing a follow-up does: ask for a chart, for a list after a chart, narrow down,
    // another period, another value, or ask something else about the same.
    private static readonly string[] GeneralExamples =
    [
        "\"daftar pesanan rak R-99 Maret 2025\" / \"buatkan grafiknya\" -> \"buatkan grafik pesanan rak R-99 Maret 2025\"",
        "\"pie pesanan per rak\" / \"yang tertunda apa saja?\" -> \"pesanan yang tertunda apa saja?\"",
        "\"pesanan mana yang masih tertunda?\" / \"yang dari pemasok Sentosa aja\" -> \"pesanan mana yang masih tertunda dari pemasok Sentosa?\"",
        "\"pesanan mana yang masih tertunda dari pemasok Sentosa?\" / \"kalau di R-99?\" -> \"pesanan mana yang masih tertunda dari pemasok Sentosa di R-99?\"",
        "\"jumlah pesanan per rak minggu lalu\" / \"kalau bulan Mei 2025?\" -> \"jumlah pesanan per rak bulan Mei 2025\"",
        "\"pesanan rak R-99 yang masih tertunda\" / \"kalau yang sudah dikirim?\" -> \"pesanan rak R-99 yang sudah dikirim\"",
        "\"pesanan rak R-99 yang masih tertunda\" / \"mana yang paling mahal?\" -> \"pesanan rak R-99 yang masih tertunda mana yang paling mahal?\"",
        "\"daftar pesanan rak R-99 Maret 2025\" / \"oke makasih\" -> \"oke makasih\"",
    ];

    // Labels the model sometimes writes before the question.
    private static readonly string[] Labels =
        ["Rewritten message:", "Rewritten question:", "Standalone question:", "Pertanyaan:", "Pesan:", "Question:", "Message:"];

    private static readonly char[] Quotes = ['"', '\'', '`', '“', '”', '‘', '’'];

    /// <summary>
    /// The instructions for rewriting: what every rewrite is told, around the rules and examples of the toolbox, or the
    /// general ones when it brings none.
    /// </summary>
    public static string Instructions(FollowUpGuide guide)
    {
        ArgumentNullException.ThrowIfNull(guide);

        return string.Join('\n',
        [
            $"You rewrite the user's last message in a chat about {guide.About} so that it can be understood without the conversation.",
            .. (guide.Rules.Count > 0 ? guide.Rules : GeneralRules).Select(Line),
            $"- If it is not about {guide.Topic}, for example thanks or a greeting, return it unchanged.",
            "- Keep the user's language and words. Do not answer it, and add nothing else.",
            "Reply with the rewritten message only.",
            "Examples (earlier message / last message -> rewritten):",
            .. (guide.Examples.Count > 0 ? guide.Examples : GeneralExamples).Select(Line),
        ]);

        static string Line(string text) => $"- {text}";
    }

    /// <summary>
    /// The request that rewrites a message: the earlier question and the message as one transcript, without the model's
    /// answers and without tools, so the model rewrites the message instead of answering it.
    /// </summary>
    public static ChatRequest Request(ChatRequest firstRound, string earlier, string message, FollowUpGuide guide) =>
        firstRound.Continue(
            [
                new ChatTurn(ChatRole.System, Instructions(guide)),
                new ChatTurn(ChatRole.User, $"Earlier messages:\nUser: {earlier}\n\nLast message: {message.Trim()}"),
            ],
            tools: null);

    /// <summary>
    /// The request that asks for the rewrite once more: the first request, what the model wrote, and what is wrong with it.
    /// </summary>
    /// <param name="problems">Clauses such as <c>it lost "pie" of the last message</c>, from the toolbox.</param>
    public static ChatRequest Retry(ChatRequest rewrite, string refused, IReadOnlyList<RewriteProblem> problems) =>
        rewrite.Continue(
            [
                .. rewrite.Messages,
                new ChatTurn(ChatRole.Assistant, refused),
                new ChatTurn(
                    ChatRole.User,
                    $"That rewrite cannot be used: {string.Join("; ", problems.Select(problem => problem.Clause))}. Rewrite the last message again without that mistake. Reply with the rewritten message only."),
            ],
            tools: null);

    /// <summary>
    /// The rewritten question in the model's reply, without a label, quotes or notes; <c>null</c> when the reply is no
    /// question at all: empty or far too long.
    /// </summary>
    public static string? Read(string reply)
    {
        ArgumentNullException.ThrowIfNull(reply);

        var question = reply.Split('\n').Select(line => line.Trim()).FirstOrDefault(line => line.Length > 0) ?? string.Empty;
        foreach (var label in Labels.Where(label => question.StartsWith(label, StringComparison.OrdinalIgnoreCase)))
        {
            question = question[label.Length..].Trim();
        }

        question = question.Trim(Quotes).Trim();
        return question.Length == 0 || reply.Trim().Length > MaxLength ? null : question;
    }
}
