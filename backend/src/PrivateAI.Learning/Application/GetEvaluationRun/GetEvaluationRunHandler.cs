using Mediator;

namespace PrivateAI.Learning.Application.GetEvaluationRun;

/// <summary>Use case "someone compares a run with another".</summary>
public sealed class GetEvaluationRunHandler(IEvaluationRunReadOnlyRepository runs) : IQueryHandler<GetEvaluationRunQuery, RunDetails?>
{
    public async ValueTask<RunDetails?> Handle(GetEvaluationRunQuery query, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(query);

        return await runs.GetAsync(query.Number, cancellationToken);
    }
}
