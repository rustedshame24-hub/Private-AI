namespace PrivateAI.Application.Knowledge;

/// <summary>
/// A document was deleted while it was still being processed, so its status change could not be saved.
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
