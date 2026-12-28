using System.Text;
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

    // For a toolbox that brings none of its own. Measured with llama3.1:8b, ten asks per follow-up of a connector: told only
    // to add what the message leaves out, it glued the earlier question to a new one (9 of 10); told to complete a follow-up
    // "with the earlier question", it returned the earlier question (8 of 10). So the model is first told that there are two
    // kinds of message and how to tell them apart, with the new question before the follow-up.
    private static readonly string[] GeneralRules =
    [
        "The last message is either a new question or a short follow-up to the earlier question.",
        "A new question names what it asks about itself, as in \"rak mana saja yang penuh?\": return it unchanged, with nothing added from the earlier messages.",
        "A short follow-up does not say what it is about: it starts with \"yang\", \"kalau\" or \"bagaimana dengan\", or it only asks for a chart, a table or another form. Add what it leaves out from the earlier messages: what is asked about, and every condition (a name, a code, a status, a category, a period).",
        "What the follow-up says itself is kept: a period or value it names replaces the earlier period or the earlier value of the same kind, and every other earlier condition stays.",
    ];

    // About orders and shelves, with values no system has (R-99, Sentosa, March 2025): a small model copies examples, and
    // a copied value then shows. Each is one thing a follow-up does: ask for a chart, narrow down, another period, another
    // value, or start a new question.
    private static readonly string[] GeneralExamples =
    [
        "\"daftar pesanan rak R-99 Maret 2025\" / \"buatkan grafiknya\" -> \"buatkan grafik pesanan rak R-99 Maret 2025\"",
        "\"jumlah pesanan per pemasok minggu lalu\" / \"pie dong\" -> \"pie jumlah pesanan per pemasok minggu lalu\"",
        "\"pesanan mana yang masih tertunda?\" / \"yang dari pemasok Sentosa aja\" -> \"pesanan mana yang masih tertunda dari pemasok Sentosa?\"",
        "\"jumlah pesanan per rak minggu lalu\" / \"kalau bulan Mei 2025?\" -> \"jumlah pesanan per rak bulan Mei 2025\"",
        "\"pesanan rak R-99 yang masih tertunda\" / \"kalau yang sudah dikirim?\" -> \"pesanan rak R-99 yang sudah dikirim\"",
        "\"pesanan mana yang masih tertunda?\" / \"rak mana saja yang penuh?\" -> \"rak mana saja yang penuh?\"",
        "\"jumlah pesanan per rak minggu lalu\" / \"pemasok mana yang paling sering terlambat bulan ini?\" -> \"pemasok mana yang paling sering terlambat bulan ini?\"",
        "\"daftar pesanan rak R-99 Maret 2025\" / \"oke makasih\" -> \"oke makasih\"",
        "\"daftar pesanan rak R-99 Maret 2025\" / \"bisa bikin grafik apa saja?\" -> \"bisa bikin grafik apa saja?\"",
    ];

    // Labels the model sometimes writes before the question.
    private static readonly string[] Labels =
        ["Rewritten message:", "Rewritten question:", "Standalone question:", "Pertanyaan:", "Pesan:", "Question:", "Message:"];

    private static readonly char[] Quotes = ['"', '\'', '`', '“', '”', '‘', '’'];

    /// <summary>True when the conversation has earlier messages besides the new one.</summary>
    public static bool IsNeeded(IReadOnlyList<Message> conversation) => conversation.Count > 1;

    /// <summary>
    /// The conversation without the exchanges of another answer source: a reply that used the knowledge base, or tools
    /// of which none is in <paramref name="toolNames"/>, is left out with its question. Measured with qwen3:8b (2 of 2):
    /// a summary of everyone per year of service, asked of one source after "siapa aja yng tidak hadir bagian gudang bulan
    /// desember ?" of another, was rewritten for Gudang, so only the people of Gudang were counted.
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
            "- A question about what can be asked, or which charts or options there are, is not about the earlier data: return it unchanged.",
            "- Keep the user's language and words. Do not answer it, and add nothing else.",
            "Reply with the rewritten message only.",
            "Examples (earlier message / last message -> rewritten):",
            .. (guide.Examples.Count > 0 ? guide.Examples : GeneralExamples).Select(Line),
        ]);

        static string Line(string text) => $"- {text}";
    }

    /// <summary>
    /// The user's earlier questions the last message of <paramref name="conversation"/> is rewritten from, oldest first,
    /// each cut: what the model is given, and what its rewrite is held against.
    /// </summary>
    public static IReadOnlyList<string> EarlierQuestions(IReadOnlyList<Message> conversation) =>
    [
        .. conversation.SkipLast(1)
            .Where(message => message.Role == MessageRole.User)
            .TakeLast(MaxEarlierQuestions)
            .Select(message => message.Content.Trim())
            .Select(content => content.Length > MaxCharactersPerMessage ? $"{content[..MaxCharactersPerMessage]}…" : content),
    ];

    /// <summary>
    /// The request that rewrites the last message of <paramref name="conversation"/>: the user's earlier questions as
    /// one transcript, without the model's answers, so the model rewrites the message instead of answering it,
    /// without tools.
    /// </summary>
    public static ChatRequest Request(ChatRequest firstRound, IReadOnlyList<Message> conversation, FollowUpGuide guide)
    {
        var transcript = new StringBuilder("Earlier messages:\n");
        foreach (var question in EarlierQuestions(conversation))
        {
            transcript.Append("User: ").AppendLine(question);
        }

        transcript.Append("\nLast message: ").Append(conversation[^1].Content.Trim());
        return firstRound.Continue([new ChatTurn(ChatRole.System, Instructions(guide)), new ChatTurn(ChatRole.User, transcript.ToString())], tools: null);
    }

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
