using Mediator;

namespace PrivateAI.Learning.Application.GetEvaluationRun;

/// <summary>What was answered in this run? <c>null</c> when there is no such run.</summary>
/// <param name="Number">What a person calls it.</param>
public sealed record GetEvaluationRunQuery(int Number) : IQuery<RunDetails?>;
