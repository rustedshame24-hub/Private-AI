using Mediator;

namespace PrivateAI.Knowledge.Application.GetIndexStatus;

/// <summary>Use case "the user looks at how far the index is".</summary>
public sealed class GetIndexStatusHandler(IndexProgress progress) : IQueryHandler<GetIndexStatusQuery, IndexStatus>
{
    public ValueTask<IndexStatus> Handle(GetIndexStatusQuery query, CancellationToken cancellationToken) => new(progress.Current);
}
