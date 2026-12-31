namespace PrivateAI.Chat.Domain;

/// <summary>What the user thinks of a reply. It never changes a later answer by itself; it is for whoever improves them.</summary>
public sealed record MessageRating
{
    /// <summary>Longest correction: a few paragraphs, as it says what the answer should have been and is no document.</summary>
    public const int MaxCorrectionLength = 2000;

    /// <exception cref="ArgumentException">A right reply has a reason or a correction.</exception>
    public MessageRating(RatingVerdict verdict, RatingReason? reason, string? correction, DateTimeOffset ratedAt)
    {
        if (verdict == RatingVerdict.Right && (reason is not null || correction is not null))
        {
            throw new ArgumentException("Only a wrong reply has a reason or a correction.", nameof(verdict));
        }

        Verdict = verdict;
        Reason = reason;
        Correction = correction;
        RatedAt = ratedAt;
    }

    public RatingVerdict Verdict { get; }

    /// <summary>What is wrong with it; <c>null</c> when the user did not say.</summary>
    public RatingReason? Reason { get; }

    /// <summary>What the answer should have been, in the user's words; <c>null</c> when they did not say. As private as the reply.</summary>
    public string? Correction { get; }

    /// <summary>When the user last changed their mind; the same rating given again keeps its time.</summary>
    public DateTimeOffset RatedAt { get; }

    internal bool SaysTheSameAs(MessageRating? other) =>
        other is not null && (Verdict, Reason, Correction) == (other.Verdict, other.Reason, other.Correction);
}

public enum RatingVerdict
{
    Right,
    Wrong,
}

/// <summary>What is wrong with a reply, as far as a user can tell.</summary>
public enum RatingReason
{
    /// <summary>It was answered from the wrong place, such as a document instead of a system.</summary>
    WrongSource,

    /// <summary>A number, a name or another fact in it is wrong.</summary>
    WrongData,

    /// <summary>It may be true, but is not what was asked.</summary>
    NotAnswered,

    Other,
}
