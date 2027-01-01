using Mediator;
using PrivateAI.Chat.Contracts;

namespace PrivateAI.Memory.Application.ListNotes;

public sealed class ListNotesHandler(IMemoryReadOnlyRepository memory, ISender sender, TimeProvider clock) : IQueryHandler<ListNotesQuery, RememberedNotes>
{
    public async ValueTask<RememberedNotes> Handle(ListNotesQuery query, CancellationToken cancellationToken)
    {
        var notes = await memory.ListNotesAsync(cancellationToken);
        var titles = await sender.Send(
            new ConversationTitlesQuery([.. notes.Select(note => note.ConversationId).OfType<Guid>().Distinct()]), cancellationToken);
        var today = clock.Today();
        return new RememberedNotes(
            await memory.IsOnAsync(cancellationToken),
            [
                .. notes.Select(note => new ListedNote(
                    note,
                    note.ConversationId is { } conversation ? titles.GetValueOrDefault(conversation) : null,
                    IsOver: note.ValidUntil < today)),
            ]);
    }
}
