namespace PrivateAI.Chat.Domain;

/// <summary>
/// What the first messages of a conversation were about: what the user told, in a few lines the model wrote, and what else was
/// asked, in the user's own words. The messages stay as they are; this goes in their place when they no longer fit in what the model
/// can see (ADR-0041).
/// </summary>
/// <remarks>
/// It never has what a system or a document answered: that goes out of date, and who may see it can change. As private as its
/// conversation, and deleted with it.
/// </remarks>
public sealed class HistorySummary
{
    internal HistorySummary(Guid conversationId, int messageCount, string facts, IReadOnlyList<string> asked, string? model, DateTimeOffset writtenAt)
    {
        ConversationId = conversationId;
        MessageCount = messageCount;
        Facts = facts;
        Asked = asked;
        Model = model;
        WrittenAt = writtenAt;
    }

    public Guid ConversationId { get; private set; }

    /// <summary>How many of the conversation's messages it is about, from the first.</summary>
    public int MessageCount { get; private set; }

    /// <summary>What the user told, chose and decided, and was advised about that; empty when they told nothing.</summary>
    public string Facts { get; private set; }

    /// <summary>The facts one by one, without the dash in front of each.</summary>
    public IReadOnlyList<string> FactLines =>
        [.. Facts.Split('\n').Select(line => line.TrimStart(' ', '-', '*').TrimEnd()).Where(line => line.Length > 0)];

    /// <summary>The questions that tell nothing about the user, the oldest first.</summary>
    public IReadOnlyList<string> Asked { get; private set; }

    /// <summary>Model that wrote the facts; <c>null</c> as long as there are none.</summary>
    public string? Model { get; private set; }

    public DateTimeOffset WrittenAt { get; private set; }

    /// <summary>Whether the messages had nothing to keep, such as only a greeting.</summary>
    public bool IsEmpty => Facts.Length == 0 && Asked.Count == 0;

    /// <summary>Puts a summary of more messages in place of this one.</summary>
    internal void Rewrite(int messageCount, string facts, IReadOnlyList<string> asked, string? model, DateTimeOffset writtenAt) =>
        (MessageCount, Facts, Asked, Model, WrittenAt) = (messageCount, facts, asked, model, writtenAt);
}
