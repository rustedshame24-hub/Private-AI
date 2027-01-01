using PrivateAI.Memory.Application.ListNotes;
using PrivateAI.Memory.Domain;

namespace PrivateAI.Memory.Application;

/// <summary>Reads what is remembered of the current user; nothing it returns can be saved. Implemented in PrivateAI.Infrastructure.</summary>
public interface IMemoryReadOnlyRepository
{
    /// <summary>Whether anything may be used. On until the user turns it off.</summary>
    Task<bool> IsOnAsync(CancellationToken cancellationToken);

    /// <summary>Every note, the one that changed last first.</summary>
    Task<IReadOnlyList<SavedNote>> ListNotesAsync(CancellationToken cancellationToken);

    /// <summary>What was proposed, whether or not anything may be used.</summary>
    Task<ProposalsSoFar> ReadProposalsAsync(CancellationToken cancellationToken);
}

/// <param name="ValidUntil">The last day it holds; <c>null</c> when it holds until it is deleted.</param>
/// <param name="ConversationId">Where it was said; <c>null</c> when it was written by itself.</param>
public sealed record SavedNote(
    Guid Id, string Text, NoteKind Kind, DateOnly? ValidUntil, Guid? ConversationId, DateTimeOffset CreatedAt, DateTimeOffset ChangedAt)
{
    internal static SavedNote Of(MemoryNote note) =>
        new(note.Id, note.Text, note.Kind, note.ValidUntil, note.ConversationId, note.CreatedAt, note.ChangedAt);
}
