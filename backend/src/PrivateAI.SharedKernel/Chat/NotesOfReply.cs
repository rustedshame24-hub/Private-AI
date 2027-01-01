namespace PrivateAI.SharedKernel.Chat;

/// <summary>
/// What a reply had to do with the notes the user wants to be remembered, by their ids. Their text is not repeated: a note that is
/// deleted cannot come back from an old reply.
/// </summary>
/// <param name="Read">The notes the model read for it.</param>
/// <param name="Saved">The note the message asked for, which the user can take back.</param>
/// <param name="MayReplace">An earlier note about nearly the same as that one, which the user may want to delete.</param>
/// <param name="Listed">The notes the user asked to see, latest first; <c>null</c> when they did not.</param>
public sealed record NotesOfReply(IReadOnlyList<Guid> Read, Guid? Saved = null, Guid? MayReplace = null, IReadOnlyList<Guid>? Listed = null)
{
    public bool Equals(NotesOfReply? other) =>
        other is not null && Read.SequenceEqual(other.Read) && Saved == other.Saved && MayReplace == other.MayReplace
        && (Listed ?? []).SequenceEqual(other.Listed ?? []);

    public override int GetHashCode() => HashCode.Combine(Read.Count, Saved, MayReplace, Listed?.Count ?? 0);
}
