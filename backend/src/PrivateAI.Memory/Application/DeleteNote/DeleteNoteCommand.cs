using Mediator;

namespace PrivateAI.Memory.Application.DeleteNote;

/// <summary>The user wants a note to be forgotten. Answers <c>false</c> when there is no such note.</summary>
public sealed record DeleteNoteCommand(Guid Id) : ICommand<bool>;
