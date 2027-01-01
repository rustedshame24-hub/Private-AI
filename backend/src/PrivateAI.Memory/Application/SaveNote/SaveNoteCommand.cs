using Mediator;
using PrivateAI.Memory.Domain;
using PrivateAI.SharedKernel.Messaging;

namespace PrivateAI.Memory.Application.SaveNote;

/// <summary>The user wants something to be remembered.</summary>
/// <param name="Text">In their own words.</param>
/// <param name="Kind">A <see cref="NoteKind"/> as the API writes it; <c>null</c> to go by the words.</param>
/// <param name="ValidUntil">The last day it holds.</param>
/// <param name="ConversationId">Where they said it, a conversation of their own; the note is deleted with it.</param>
public sealed record SaveNoteCommand(string? Text, string? Kind = null, DateOnly? ValidUntil = null, Guid? ConversationId = null)
    : ICommand<Validated<NoteSaved>>;

/// <param name="Note">The note, or the one that said the same already.</param>
/// <param name="MayReplace">An earlier note about nearly the same, which the user may want to delete now.</param>
/// <param name="IsNew">Whether it was not there before.</param>
public sealed record NoteSaved(SavedNote Note, SavedNote? MayReplace, bool IsNew);
