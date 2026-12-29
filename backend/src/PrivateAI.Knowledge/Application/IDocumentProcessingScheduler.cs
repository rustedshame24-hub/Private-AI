namespace PrivateAI.Knowledge.Application;

/// <summary>
/// Hands uploaded and deleted documents to the background worker, so the request answers right away
/// instead of waiting for every chunk to be embedded or removed. Implemented in the API host.
/// </summary>
public interface IDocumentProcessingScheduler
{
    /// <summary>Asks for what is left to do for the document to be done soon. Never blocks.</summary>
    void Schedule(UnfinishedDocument document);
}
