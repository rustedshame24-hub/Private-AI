using Mediator;
using PrivateAI.SharedKernel.Messaging;

namespace PrivateAI.Learning.Application.ListTestQuestions;

/// <summary>Which test questions are there? Latest first.</summary>
/// <param name="Limit">Most to return; <c>null</c> for <see cref="ListLimit.Default"/>.</param>
public sealed record ListTestQuestionsQuery(int? Limit) : IQuery<Validated<IReadOnlyList<TestQuestionDetails>>>;
