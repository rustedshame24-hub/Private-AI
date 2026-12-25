namespace PrivateAI.Knowledge.Application;

/// <summary>
/// The same file was uploaded twice at the same moment, so the duplicate check before saving could not
/// see it. The database's unique content hash stops the second insert.
/// </summary>
public sealed class DuplicateKnowledgeDocumentException : Exception
{
    public DuplicateKnowledgeDocumentException(string contentHash, Exception innerException)
        : base($"A document with content hash {contentHash} already exists.", innerException)
    {
        ContentHash = contentHash;
    }

    public string ContentHash { get; }
}
