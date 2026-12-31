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
/// The instructions are the frame in follow-up.md with the part of the toolbox the reply uses (<see cref="FollowUpGuide"/>), and the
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

        return ChatPrompts.FollowUp.Write(
            "instructions",
            ("about", guide.About),
            ("topic", guide.Topic),
            ("rules", Lines(guide.Rules, "general rules")),
            ("examples", Lines(guide.Examples, "general examples")));

        static string Lines(IReadOnlyList<string> own, string general) =>
            own.Count > 0 ? string.Join('\n', own.Select(text => $"- {text}")) : ChatPrompts.FollowUp[general];
    }

    /// <summary>
    /// The request that rewrites a message: the earlier question and the message as one transcript, without the model's
    /// answers and without tools, so the model rewrites the message instead of answering it.
    /// </summary>
    public static ChatRequest Request(ChatRequest firstRound, string earlier, string message, FollowUpGuide guide) =>
        firstRound.Continue(
            [
                new ChatTurn(ChatRole.System, Instructions(guide)),
                new ChatTurn(ChatRole.User, ChatPrompts.FollowUp.Write("messages", ("earlier", earlier), ("message", message.Trim()))),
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
                    ChatPrompts.FollowUp.Write("refused", ("problems", string.Join("; ", problems.Select(problem => problem.Clause))))),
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
