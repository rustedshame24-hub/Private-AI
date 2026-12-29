namespace PrivateAI.Knowledge.Application;

/// <summary>How far the document index is.</summary>
public enum IndexState
{
    /// <summary>Being checked or built.</summary>
    Building = 0,

    /// <summary>Checking or building failed; it is tried again by itself.</summary>
    Waiting = 1,

    /// <summary>Built with today's settings.</summary>
    Ready = 2,
}

/// <summary>The state of the index, as the user sees it.</summary>
/// <param name="Searchable">Whether the documents can be searched now: with an older index while a new one is built.</param>
/// <param name="DocumentsDone">Documents already in the index being built.</param>
/// <param name="DocumentsTotal">Documents it will have.</param>
/// <param name="Problem">Why it waits; <c>null</c> unless <paramref name="State"/> is <see cref="IndexState.Waiting"/>.</param>
public sealed record IndexStatus(IndexState State, bool Searchable, int DocumentsDone, int DocumentsTotal, string? Problem);

/// <summary>
/// Remembers how far the building of the index is, for whoever asks. One instance for the whole API (singleton); written by
/// the background worker, read by requests.
/// </summary>
public sealed class IndexProgress
{
    private volatile IndexStatus _current = new(IndexState.Building, Searchable: false, 0, 0, Problem: null);

    public IndexStatus Current => _current;

    /// <summary>A new index is being built.</summary>
    /// <param name="documents">How many documents it will have.</param>
    /// <param name="searchable">Whether an older index answers meanwhile.</param>
    public void Begin(int documents, bool searchable) =>
        _current = new IndexStatus(IndexState.Building, searchable, 0, documents, Problem: null);

    public void DocumentDone() => _current = _current with { DocumentsDone = _current.DocumentsDone + 1 };

    public void Wait(string problem) => _current = _current with { State = IndexState.Waiting, Problem = problem };

    public void Finish() => _current = _current with { State = IndexState.Ready, Searchable = true, Problem = null };
}
