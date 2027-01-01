using Mediator;

namespace PrivateAI.Memory.Application.TurnMemoryOnOrOff;

/// <summary>The user says whether notes and earlier conversations may be used. Nothing is deleted.</summary>
public sealed record TurnMemoryOnOrOffCommand(bool IsOn) : ICommand;
