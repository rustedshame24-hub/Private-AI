using Mediator;
using PrivateAI.Knowledge.Contracts;
using PrivateAI.Knowledge.Domain;

namespace PrivateAI.Knowledge.Application.CleanUpDocument;

/// <summary>
/// Use case "remove what is left of a document": of a deleted one its chunks and then its text, of one replaced by a newer version
/// only its chunks.
/// </summary>
/// <remarks>
/// The chunks go first, because the row is what remembers that something is left to do: the other order could leave chunks
/// behind that nothing points to.
/// </remarks>
public sealed class CleanUpDocumentHandler(IKnowledgeDocumentRepository repository, IKnowledgeIndex index)
    : ICommandHandler<CleanUpDocumentCommand, bool>
{
    /// <exception cref="KnowledgeIndexException">The index is unreachable; the document keeps its status and is tried again.</exception>
    public async ValueTask<bool> Handle(CleanUpDocumentCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);

        var status = await repository.GetStatusAsync(command.DocumentId, cancellationToken);
        if (status is not (DocumentStatus.Deleting or DocumentStatus.Replaced))
        {
            return false;
        }

        await index.DeleteDocumentAsync(command.DocumentId, cancellationToken);
        await (status is DocumentStatus.Deleting
            ? repository.RemoveAsync(command.DocumentId, cancellationToken)
            : repository.SetChunkCountAsync(command.DocumentId, 0, cancellationToken));
        return true;
    }
}
