namespace PrivateAI.SharedKernel.Chat;

/// <summary>
/// A conversation that a reply in another one refers to. Kept with the reply, without what was said in it, so the reference still
/// makes sense after that conversation is deleted.
/// </summary>
/// <param name="Number">Citation number, starting at 1.</param>
/// <param name="ConversationId">The conversation (it may have been deleted since).</param>
/// <param name="Title">Its title then.</param>
/// <param name="At">When that what the reply is about was said.</param>
public sealed record EarlierConversation(int Number, Guid ConversationId, string Title, DateTimeOffset At)
{
    public int Number { get; } = Number >= 1
        ? Number
        : throw new ArgumentOutOfRangeException(nameof(Number), Number, "Citation numbers start at 1.");

    public string Title { get; } = !string.IsNullOrWhiteSpace(Title)
        ? Title
        : throw new ArgumentException("A reference needs the conversation's title.", nameof(Title));
}
