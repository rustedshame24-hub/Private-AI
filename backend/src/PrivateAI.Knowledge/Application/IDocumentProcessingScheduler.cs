namespace PrivateAI.Knowledge.Application;

/// <summary>
/// Hands uploaded documents to background processing, so the upload request answers right away
/// instead of waiting for every chunk to be embedded. Implemented in the API host.
/// </summary>
public interface IDocumentProcessingScheduler
{
    /// <summary>Asks for the document to be processed soon. Never blocks.</summary>
    void Schedule(UnprocessedDocument document);
}
