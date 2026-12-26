using Mediator;
using PrivateAI.SharedKernel.Messaging;

namespace PrivateAI.Knowledge.Application.ListDocuments;

/// <summary>Use case "the user looks at the knowledge page".</summary>
public sealed class ListDocumentsHandler(IKnowledgeDocumentReadOnlyRepository documents)
    : IQueryHandler<ListDocumentsQuery, Validated<IReadOnlyList<KnowledgeDocumentSummary>>>
{
    public async ValueTask<Validated<IReadOnlyList<KnowledgeDocumentSummary>>> Handle(
        ListDocumentsQuery query, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(query);

        return Validated.Accept(await documents.ListAsync(query.Limit ?? ListLimit.Default, cancellationToken));
    }
}
