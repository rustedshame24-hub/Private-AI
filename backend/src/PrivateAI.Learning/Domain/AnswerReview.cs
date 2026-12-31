using PrivateAI.SharedKernel.Identity;

namespace PrivateAI.Learning.Domain;

/// <summary>
/// What a person decided after looking at how a question was answered. It belongs to the question, as one that failed has no
/// answer, and is deleted with it.
/// </summary>
public sealed class AnswerReview
{
    private AnswerReview(Guid questionId, TenantId tenantId, ReviewDecision decision, UserId decidedBy, DateTimeOffset decidedAt)
    {
        QuestionId = questionId;
        TenantId = tenantId;
        Decision = decision;
        DecidedBy = decidedBy;
        DecidedAt = decidedAt;
    }

    public Guid QuestionId { get; private set; }

    public TenantId TenantId { get; private set; }

    public ReviewDecision Decision { get; private set; }

    public UserId DecidedBy { get; private set; }

    /// <summary>An answer that is rated wrong after this is to be looked at again.</summary>
    public DateTimeOffset DecidedAt { get; private set; }

    public static AnswerReview Of(Guid questionId, ReviewDecision decision, ICurrentUser reviewer, DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(reviewer);

        return new AnswerReview(questionId, reviewer.TenantId, decision, reviewer.UserId, now);
    }

    /// <summary>Replaces the decision, after the answer came up again.</summary>
    public void DecideAgain(ReviewDecision decision, ICurrentUser reviewer, DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(reviewer);

        (Decision, DecidedBy, DecidedAt) = (decision, reviewer.UserId, now);
    }
}

/// <summary>What is done with an answer that was looked at. Either way it leaves the list.</summary>
public enum ReviewDecision
{
    /// <summary>It was wrong, and what caused it is taken care of.</summary>
    Done,

    /// <summary>Nothing needs to be done about it.</summary>
    Ignored,

    /// <summary>It is a test question now (<see cref="TestQuestion"/>). Decided by making one, never by itself.</summary>
    BecameTest,
}
