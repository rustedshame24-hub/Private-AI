using Mediator;
using PrivateAI.Knowledge.Contracts;

namespace PrivateAI.Knowledge.Application.CleanUpDocument;

/// <summary>Use case "remove a deleted document": its chunks from the index, then its text.</summary>
/// <remarks>
/// The chunks go before the row, because the row is what remembers that something is left to do: the other order could leave
/// chunks behind that nothing points to.
/// </remarks>
public sealed class CleanUpDocumentHandler(IKnowledgeDocumentRepository repository, IKnowledgeIndex index)
    : ICommandHandler<CleanUpDocumentCommand, bool>
{
    /// <exception cref="KnowledgeIndexException">The index is unreachable; the document stays marked and is tried again.</exception>
    public async ValueTask<bool> Handle(CleanUpDocumentCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);

        if (!await repository.IsDeletingAsync(command.DocumentId, cancellationToken))
        {
            return false;
        }

        await index.DeleteDocumentAsync(command.DocumentId, cancellationToken);
        await repository.RemoveAsync(command.DocumentId, cancellationToken);
        return true;
    }
}
