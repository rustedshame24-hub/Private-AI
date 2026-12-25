using Mediator;
using PrivateAI.Knowledge.Contracts;

namespace PrivateAI.Knowledge.Application.DeleteDocument;

/// <summary>Use case "the user deletes a document": remove its chunks from the index, then the document.</summary>
/// <remarks>
/// Chunks go first: if the index is down, nothing changes and the user can simply retry. The other
/// order would leave chunks behind that no document points to.
/// </remarks>
public sealed class DeleteDocumentHandler(IKnowledgeDocumentRepository repository, IKnowledgeIndex index)
    : ICommandHandler<DeleteDocumentCommand, bool>
{
    /// <exception cref="KnowledgeIndexException">The index is unreachable; the document is kept.</exception>
    public async ValueTask<bool> Handle(DeleteDocumentCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);

        await index.DeleteDocumentAsync(command.DocumentId, cancellationToken);
        return await repository.DeleteAsync(command.DocumentId, cancellationToken);
    }
}
