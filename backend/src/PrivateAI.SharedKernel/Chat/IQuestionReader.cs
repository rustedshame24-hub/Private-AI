using PrivateAI.SharedKernel.Tools;

namespace PrivateAI.SharedKernel.Chat;

/// <summary>How a message goes on from the question before it.</summary>
public enum QuestionRelation
{
    /// <summary>A question of its own: nothing of the earlier one comes along.</summary>
    New,

    /// <summary>It only makes sense with the earlier question, and keeps whatever it does not replace.</summary>
    FollowUp,

    /// <summary>It may be either: "mana yang terlambat?" after a question about one shelf.</summary>
    Unclear,
}

/// <summary>
/// Reads from the words of a message whether it goes on from an earlier question to the same source (ADR-0031). Code, and
/// not the model: a small model carries the conditions of the earlier question into a new one, and the answer looks right
/// while it is about a part of the data only.
/// </summary>
public interface IQuestionReader
{
    /// <summary>Whether the message names what this source has data about, such as "pesanan".</summary>
    bool NamesData(string message);

    /// <summary>Whether the message only asks what can be asked: "ada pilihan chart apa aja?".</summary>
    bool AsksForHelp(string message);

    /// <param name="earlier">The question before it, complete with everything it took from the ones before.</param>
    /// <param name="today">The user's date, for periods such as "bulan lalu".</param>
    QuestionRelation Relate(string message, string earlier, DateOnly today);

    /// <summary>
    /// The message as a new question the source can answer: as typed, and with the period of the earlier question when the
    /// source cannot be asked without one and the message names none.
    /// </summary>
    string AsNewQuestion(string message, string earlier, DateOnly today);

    /// <summary>
    /// <see cref="AsNewQuestion"/>, and in words that leave no doubt that it is about all of the data: "mana yang tertunda, dari
    /// semua pesanan?". For the user to choose, next to the message completed with the earlier question.
    /// </summary>
    string AboutEverything(string message, string earlier, DateOnly today);

    /// <summary>
    /// The message completed by code, for when the model could not: "mana yang tertunda, dari pesanan rak R-07?". <c>null</c>
    /// when it has a condition that may replace one of the earlier question, or asks for nothing.
    /// </summary>
    string? WithEarlier(string message, string earlier, DateOnly today);

    /// <summary>
    /// The conditions of the earlier question that still hold and that the rewrite does not have. None for a follow-up with a
    /// condition of its own, as "kalau rak R-12?" replaces the rack: which one, only the model can tell.
    /// </summary>
    IReadOnlyList<RewriteProblem> LostFromEarlier(FollowUpRewrite rewrite);
}
