using Mediator;

namespace PrivateAI.Knowledge.Application.ListUnfinishedDocuments;

/// <summary>Use case "the API starts and picks up the work an earlier run left".</summary>
public sealed class ListUnfinishedDocumentsHandler(IKnowledgeDocumentReadOnlyRepository documents)
    : IQueryHandler<ListUnfinishedDocumentsQuery, IReadOnlyList<Guid>>
{
    public async ValueTask<IReadOnlyList<Guid>> Handle(ListUnfinishedDocumentsQuery query, CancellationToken cancellationToken) =>
        await documents.ListProcessingIdsAsync(cancellationToken);
}
