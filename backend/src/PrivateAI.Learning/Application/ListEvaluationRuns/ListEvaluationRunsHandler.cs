using Mediator;

namespace PrivateAI.Learning.Application.ListEvaluationRuns;

/// <summary>Use case "someone looks for the runs to compare".</summary>
public sealed class ListEvaluationRunsHandler(IEvaluationRunReadOnlyRepository runs) : IQueryHandler<ListEvaluationRunsQuery, IReadOnlyList<RunSummary>>
{
    public async ValueTask<IReadOnlyList<RunSummary>> Handle(ListEvaluationRunsQuery query, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(query);

        return await runs.ListAsync(query.Limit, cancellationToken);
    }
}
