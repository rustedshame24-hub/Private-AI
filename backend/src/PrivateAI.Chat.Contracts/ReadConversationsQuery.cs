using Mediator;

namespace PrivateAI.Chat.Contracts;

/// <summary>What was said in these conversations of the current user? Those that are gone, or are somebody else's, are left out.</summary>
public sealed record ReadConversationsQuery(IReadOnlyList<Guid> ConversationIds) : IQuery<IReadOnlyList<ConversationRead>>;

/// <param name="Facts">What the user told, a line each.</param>
/// <param name="Exchanges">Every question but greetings, the oldest first.</param>
public sealed record ConversationRead(Guid ConversationId, string Title, IReadOnlyList<string> Facts, IReadOnlyList<ExchangeRead> Exchanges);

/// <param name="Sequence">The place of the question in its conversation.</param>
/// <param name="Answer">
/// What the model answered by itself, without the sentences that repeat what a system or a document said; <c>null</c> when there
/// is nothing of it left, or one of those answered. That has to be looked up again: it goes out of date, and who may see it can change.
/// </param>
/// <param name="AnsweredFrom">The name of the system that answered, or "Dokumen"; <c>null</c> when the model did by itself.</param>
public sealed record ExchangeRead(int Sequence, DateTimeOffset AskedAt, string Question, string? Answer, string? AnsweredFrom);
