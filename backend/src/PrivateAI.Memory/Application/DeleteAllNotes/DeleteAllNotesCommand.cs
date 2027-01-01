using Mediator;

namespace PrivateAI.Memory.Application.DeleteAllNotes;

/// <summary>The user wants every note to be forgotten. Answers how many there were.</summary>
public sealed record DeleteAllNotesCommand : ICommand<int>;
