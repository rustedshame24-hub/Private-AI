using Mediator;
using PrivateAI.Knowledge.Contracts;

namespace PrivateAI.Knowledge.Application.AnyDocumentReady;

/// <summary>Use case "can the documents answer a question": when not, the chat does not offer them.</summary>
public sealed class AnyDocumentReadyHandler(IKnowledgeDocumentReadOnlyRepository documents) : IQueryHandler<AnyDocumentReadyQuery, bool>
{
    public async ValueTask<bool> Handle(AnyDocumentReadyQuery query, CancellationToken cancellationToken) =>
        await documents.AnyReadyAsync(cancellationToken);
}
