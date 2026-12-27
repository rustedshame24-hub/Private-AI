using Mediator;
using PrivateAI.Chat.Domain;
using PrivateAI.SharedKernel.Chat;

namespace PrivateAI.Chat.Application.TryQuestion;

/// <summary>Where would a new conversation's first question be answered from, and with which tools? Nothing is saved.</summary>
public sealed record TryQuestionQuery(string Question) : IQuery<TriedQuestion>;

/// <param name="Label">The source's name for this customer.</param>
/// <param name="ToolCalls">The tools the model called, in order. They really ran.</param>
/// <param name="LeftOut">The arguments the model filled in although the question does not mention them, by name.</param>
/// <param name="HintFailure">Why a source could not look at the question before one was chosen; <c>null</c> when all could.</param>
public sealed record TriedQuestion(
    SourceId Source, string Label, IReadOnlyList<MessageToolCall> ToolCalls, IReadOnlyList<string> LeftOut, Exception? HintFailure);
