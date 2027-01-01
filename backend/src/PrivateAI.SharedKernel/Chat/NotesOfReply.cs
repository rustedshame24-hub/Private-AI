namespace PrivateAI.SharedKernel.Chat;

/// <summary>
/// What a reply had to do with the notes the user wants to be remembered, by their ids. Their text is not repeated: a note that is
/// deleted cannot come back from an old reply.
/// </summary>
/// <param name="Read">The notes the model read for it; empty when it only saved one.</param>
public sealed record NotesOfReply(IReadOnlyList<Guid> Read)
{
    public bool Equals(NotesOfReply? other) => other is not null && Read.SequenceEqual(other.Read);

    public override int GetHashCode() => Read.Count;
}
