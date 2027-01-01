using Mediator;

namespace PrivateAI.Memory.Application.DeleteAllNotes;

/// <summary>The user wants every note to be forgotten, and what was proposed to them. Answers how many notes there were.</summary>
public sealed record DeleteAllNotesCommand : ICommand<int>;
