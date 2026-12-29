namespace PrivateAI.Knowledge.Application;

/// <summary>
/// A document was deleted while its status was being changed, so nothing was saved. The deleted document is left out of the
/// unit of work from then on: what else was changed can be saved again.
/// </summary>
public sealed class KnowledgeDocumentDeletedException : Exception
{
    public KnowledgeDocumentDeletedException(Guid documentId, Exception innerException)
        : base($"Document {documentId} was deleted by another request.", innerException)
    {
        DocumentId = documentId;
    }

    public Guid DocumentId { get; }
}
