using Mediator;

namespace PrivateAI.Chat.Contracts;

/// <summary>
/// What does the model say about a text, in a few words? A round that nobody sees and that is not part of a conversation. The answer
/// can be anything: whoever asks decides which answers count.
/// </summary>
/// <param name="Model">One of the chat's models.</param>
/// <param name="Question">What it is asked about every text.</param>
/// <param name="Examples">Given as turns of a conversation, which a small model follows much better than the same in its instructions.</param>
public sealed record DescribeTextQuery(string Model, string Question, IReadOnlyList<DescribedText> Examples, string Text) : IQuery<string>;

public sealed record DescribedText(string Text, string Description);
