using Mediator;

namespace PrivateAI.Knowledge.Application.DeleteDocument;

/// <summary>
/// Use case "the user deletes a document": mark it, which hides it from every list and search, and leave the removing to the
/// background worker (<see cref="CleanUpDocument.CleanUpDocumentHandler"/>).
/// </summary>
/// <remarks>
/// The text is in PostgreSQL and the chunks are in the index, and nothing can remove both at once. The mark is one write, so
/// from the user's side the document is gone or it is not; what is left is finished after a restart too.
/// </remarks>
public sealed class DeleteDocumentHandler(IKnowledgeDocumentRepository repository, IDocumentProcessingScheduler scheduler)
    : ICommandHandler<DeleteDocumentCommand, bool>
{
    public async ValueTask<bool> Handle(DeleteDocumentCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);

        if (await repository.MarkDeletingAsync(command.DocumentId, cancellationToken) is not { } document)
        {
            return false;
        }

        scheduler.Schedule(document);
        return true;
    }
}
