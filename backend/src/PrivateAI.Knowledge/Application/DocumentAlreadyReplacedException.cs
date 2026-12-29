namespace PrivateAI.Knowledge.Application;

/// <summary>
/// Another new version of the same document was uploaded first. The database allows one at a time, so that there is always one
/// version in force.
/// </summary>
public sealed class DocumentAlreadyReplacedException : Exception
{
    public DocumentAlreadyReplacedException(Guid documentId, Exception innerException)
        : base($"Document {documentId} already has a newer version.", innerException)
    {
        DocumentId = documentId;
    }

    /// <summary>The document both of them replace.</summary>
    public Guid DocumentId { get; }
}
