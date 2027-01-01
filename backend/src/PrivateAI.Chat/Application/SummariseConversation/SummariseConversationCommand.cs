using Mediator;
using PrivateAI.Chat.Application.Summaries;

namespace PrivateAI.Chat.Application.SummariseConversation;

/// <summary>Summarise the messages no summary is about yet. Sent by the background worker, one conversation at a time.</summary>
public sealed record SummariseConversationCommand(Guid ConversationId) : ICommand<SummariseConversationOutcome>;

/// <summary>Result of <see cref="SummariseConversationCommand"/>, for the background worker to log.</summary>
public abstract record SummariseConversationOutcome(Guid ConversationId);

/// <summary>The summary is now about every message there was.</summary>
/// <param name="MessageCount">How many that are.</param>
/// <param name="ModelRequests">
/// How often the model was asked: not at all when the user told nothing, and more than once for a long conversation or a refused reply.
/// </param>
public sealed record ConversationSummarised(Guid ConversationId, int MessageCount, int ModelRequests) : SummariseConversationOutcome(ConversationId);

/// <summary>What the model wrote could not be used twice, so the conversation keeps the summary it had, or none.</summary>
/// <param name="Problems">What was wrong, without what it said.</param>
public sealed record SummaryRefused(Guid ConversationId, IReadOnlyList<SummaryProblemKind> Problems) : SummariseConversationOutcome(ConversationId);

/// <summary>Nothing was done: the conversation is gone, or is summarised already.</summary>
public sealed record NothingToSummarise(Guid ConversationId) : SummariseConversationOutcome(ConversationId);
