using Mediator;

namespace PrivateAI.Learning.Application.ListEvaluationRuns;

/// <summary>Which runs are there? Latest first.</summary>
public sealed record ListEvaluationRunsQuery(int Limit) : IQuery<IReadOnlyList<RunSummary>>;
