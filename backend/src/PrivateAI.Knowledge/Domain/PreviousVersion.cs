namespace PrivateAI.Knowledge.Domain;

/// <summary>The document a new version is uploaded for.</summary>
/// <param name="Id">Id of that document.</param>
/// <param name="Number">Its version number; the new version gets the next one.</param>
public sealed record PreviousVersion(Guid Id, int Number);
