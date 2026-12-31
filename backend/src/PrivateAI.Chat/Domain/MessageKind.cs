namespace PrivateAI.Chat.Domain;

/// <summary>What a message is, seen from the question about data before it (ADR-0031).</summary>
public enum MessageKind
{
    /// <summary>No data was asked for before it.</summary>
    First,

    /// <summary>A question of its own to the same source: answered as typed.</summary>
    New,

    /// <summary>It goes on from the question before it, and is completed from it.</summary>
    FollowUp,

    /// <summary>Another source answers it, so nothing of the question before it comes along.</summary>
    OtherTopic,

    /// <summary>It may be a new question or a follow-up, so the user is asked which.</summary>
    Unclear,

    /// <summary>The letter of a question the user was asked to choose from.</summary>
    Choice,
}
