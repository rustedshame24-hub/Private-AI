using Mediator;
using PrivateAI.Chat.Contracts;
using PrivateAI.Memory.Domain;
using PrivateAI.SharedKernel.Identity;
using PrivateAI.SharedKernel.Messaging;
using PrivateAI.SharedKernel.Search;

namespace PrivateAI.Memory.Application.SaveNote;

/// <summary>
/// Use case "the user wants something to be remembered". It is always saved, also when an earlier note is about nearly the same: code
/// cannot tell whether it replaces that one (<see cref="MemoryOptions.MinSameScore"/>), so the user is asked afterwards.
/// </summary>
public sealed class SaveNoteHandler(
    INoteRepository notes,
    IProposalRepository proposals,
    IMemoryUnitOfWork unitOfWork,
    NoteVectors vectors,
    MemoryOptions options,
    ISender sender,
    ICurrentUser user,
    TimeProvider clock)
    : ICommandHandler<SaveNoteCommand, Validated<NoteSaved>>
{
    public async ValueTask<Validated<NoteSaved>> Handle(SaveNoteCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);

        // The database only knows that the conversation is there, not whose it is.
        if (command.ConversationId is { } conversation
            && !(await sender.Send(new ConversationTitlesQuery([conversation]), cancellationToken)).ContainsKey(conversation))
        {
            return Validated.Reject<NoteSaved>(new InvalidInput("conversationId", "There is no such conversation."));
        }

        var proposal = command.ProposalId is { } proposalId ? await proposals.GetAsync(proposalId, cancellationToken) : null;
        if (command.ProposalId is not null && proposal is null)
        {
            return Validated.Reject<NoteSaved>(new InvalidInput("proposalId", "There is no such proposal."));
        }

        var text = NoteRules.OneLine(command.Text!);
        var saved = await notes.ListAsync(cancellationToken);
        var today = clock.Today();
        if (saved.FirstOrDefault(note => string.Equals(note.Text, text, StringComparison.OrdinalIgnoreCase) && note.HoldsOn(today)) is { } same)
        {
            await AnswerAsync(proposal, cancellationToken);
            return Validated.Accept(new NoteSaved(SavedNote.Of(same), MayReplace: null, IsNew: false));
        }

        if (saved.Count >= MemoryNote.MaxPerUser)
        {
            return Validated.Reject<NoteSaved>(new InvalidInput("text", $"There are {MemoryNote.MaxPerUser} notes already. Delete some first."));
        }

        var kind = EnumCode.TryRead<NoteKind>(command.Kind, out var given) ? given : NoteWords.KindOf(text);
        var added = MemoryNote.Of(text, kind, command.ValidUntil, proposal?.ConversationId ?? command.ConversationId, user, clock.GetUtcNow());
        var alike = await FindAlikeAsync(added, [.. saved.Where(note => note.HoldsOn(today))], cancellationToken);
        notes.Add(added);
        MarkSaved(proposal);
        await unitOfWork.SaveChangesAsync(cancellationToken);
        return Validated.Accept(new NoteSaved(SavedNote.Of(added), alike is null ? null : SavedNote.Of(alike), IsNew: true));
    }

    private async Task AnswerAsync(MemoryProposal? proposal, CancellationToken cancellationToken)
    {
        if (MarkSaved(proposal))
        {
            await unitOfWork.SaveChangesAsync(cancellationToken);
        }
    }

    /// <summary>One that was answered before, as by a second click, stays as it is.</summary>
    private bool MarkSaved(MemoryProposal? proposal)
    {
        if (proposal is not { Status: ProposalStatus.Open })
        {
            return false;
        }

        proposal.Saved(clock.GetUtcNow());
        return true;
    }

    /// <summary>The earlier note that is closest to the new one, when it is close enough to be about the same.</summary>
    private async Task<MemoryNote?> FindAlikeAsync(MemoryNote added, IReadOnlyList<MemoryNote> earlier, CancellationToken cancellationToken)
    {
        try
        {
            await vectors.FillAsync([.. earlier, added], cancellationToken);
        }
        catch (EmbeddingModelException)
        {
            // What the user asked for does not need the model: the note gets its vector when it is first looked for, and nothing is asked now.
            return null;
        }

        return earlier
            .Select(note => (Note: note, Likeness: NoteVectors.Likeness(note.Vector!, added.Vector!)))
            .Where(other => other.Likeness >= options.MinSameScore)
            .OrderByDescending(other => other.Likeness)
            .Select(other => other.Note)
            .FirstOrDefault();
    }
}
