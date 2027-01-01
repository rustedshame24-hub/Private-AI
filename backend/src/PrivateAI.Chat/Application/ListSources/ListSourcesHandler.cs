using Mediator;

namespace PrivateAI.Chat.Application.ListSources;

/// <summary>
/// Every source that is on: plain chat first, then in the order plain chat names what can be asked, and last those it does not
/// name. A source with nothing to answer from yet, such as documents before the first upload, is in it too: the user is told how to fill it.
/// </summary>
public sealed class ListSourcesHandler(AnswerSources sources) : IQueryHandler<ListSourcesQuery, IReadOnlyList<SourceDetails>>
{
    public ValueTask<IReadOnlyList<SourceDetails>> Handle(ListSourcesQuery query, CancellationToken cancellationToken) =>
        ValueTask.FromResult<IReadOnlyList<SourceDetails>>(
        [
            .. sources.All
                .OrderBy(source => source == sources.PlainChat ? 0 : 1)
                .ThenBy(source => source.Capability?.Order ?? int.MaxValue)
                .Select(source => source.Info)
                .Select(info => new SourceDetails(info.Id, sources.LabelOf(info.Id)!, info.About, info.System)),
        ]);
}
