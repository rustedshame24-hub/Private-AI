using Mediator;
using PrivateAI.Memory.Domain;
using PrivateAI.SharedKernel.Messaging;

namespace PrivateAI.Memory.Application.ChangeNote;

/// <summary>The user changes a note. Answers <c>null</c> when there is no such note.</summary>
/// <param name="Kind">A <see cref="NoteKind"/> as the API writes it.</param>
/// <param name="ValidUntil">The last day it holds; <c>null</c> when it holds until it is deleted.</param>
public sealed record ChangeNoteCommand(Guid Id, string? Text, string? Kind, DateOnly? ValidUntil) : ICommand<Validated<SavedNote?>>;
