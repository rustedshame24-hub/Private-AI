namespace PrivateAI.Chat.Domain;

/// <summary>One question the user may choose when their message could mean more than one.</summary>
/// <param name="Letter">What the user types to choose it: "A".</param>
/// <param name="Question">A whole question, understood without the conversation.</param>
public sealed record MessageChoice(string Letter, string Question)
{
    /// <summary>The most there are: with more, reading them takes longer than typing the question again.</summary>
    public const int Max = 3;

    public string Letter { get; } = !string.IsNullOrWhiteSpace(Letter)
        ? Letter
        : throw new ArgumentException("A choice needs a letter.", nameof(Letter));

    public string Question { get; } = !string.IsNullOrWhiteSpace(Question)
        ? Question
        : throw new ArgumentException("A choice needs a question.", nameof(Question));
}
