using Mediator;

namespace PrivateAI.Knowledge.Application.ListUnfinishedDocuments;

/// <summary>Use case "the API starts and picks up the work an earlier run left".</summary>
public sealed class ListUnfinishedDocumentsHandler(IKnowledgeDocumentReadOnlyRepository documents)
    : IQueryHandler<ListUnfinishedDocumentsQuery, IReadOnlyList<UnfinishedDocument>>
{
    public async ValueTask<IReadOnlyList<UnfinishedDocument>> Handle(
        ListUnfinishedDocumentsQuery query, CancellationToken cancellationToken) =>
        await documents.ListUnfinishedAsync(cancellationToken);
}
