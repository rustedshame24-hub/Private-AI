using Mediator;

namespace PrivateAI.Chat.Contracts;

/// <summary>What is a conversation of the current user about? <c>null</c> when they have no such conversation.</summary>
public sealed record ConversationTopicsQuery(Guid ConversationId) : IQuery<ConversationTopics?>;

/// <param name="Version">What it says now, as in <see cref="ConversationVersion"/>.</param>
/// <param name="Facts">What the user told, a line each; empty when they told nothing, or nobody summarised it yet.</param>
/// <param name="Questions">What was asked, without greetings and without the same question twice.</param>
public sealed record ConversationTopics(
    Guid ConversationId, string Version, IReadOnlyList<string> Facts, IReadOnlyList<QuestionTopic> Questions);

/// <param name="Sequence">The place of the question in its conversation.</param>
/// <param name="Text">What was asked, after the name of the system or "Dokumen" that answered it.</param>
public sealed record QuestionTopic(int Sequence, string Text);
