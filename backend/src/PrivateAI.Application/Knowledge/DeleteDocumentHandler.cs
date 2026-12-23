namespace PrivateAI.Application.Knowledge;

/// <summary>Use case "the user deletes a document": remove its chunks from the index, then the document.</summary>
/// <remarks>
/// Chunks go first: if the index is down, nothing changes and the user can simply retry. The other
/// order would leave chunks behind that no document points to.
/// </remarks>
public sealed class DeleteDocumentHandler(IKnowledgeDocumentRepository repository, IKnowledgeIndex index)
{
    /// <returns><c>false</c> when there was no such document.</returns>
    /// <exception cref="KnowledgeIndexException">The index is unreachable; the document is kept.</exception>
    public async Task<bool> DeleteAsync(Guid documentId, CancellationToken cancellationToken)
    {
        await index.DeleteDocumentAsync(documentId, cancellationToken);
        return await repository.DeleteAsync(documentId, cancellationToken);
    }
}
