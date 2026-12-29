namespace PrivateAI.Knowledge.Contracts;

/// <summary>Why the documents could not be searched.</summary>
public enum KnowledgeIndexError
{
    /// <summary>The index server is not running, did not answer in time, or refused the request.</summary>
    Unavailable = 0,

    /// <summary>The first index is still being built; the documents can be searched when it is finished.</summary>
    Preparing = 1,
}

/// <summary>An expected failure of the vector index, as opposed to a bug in this application.</summary>
public sealed class KnowledgeIndexException : Exception
{
    public KnowledgeIndexException(string message, Exception? innerException = null)
        : base(message, innerException)
    {
    }

    private KnowledgeIndexException(KnowledgeIndexError error, string message)
        : base(message) => Error = error;

    public KnowledgeIndexError Error { get; }

    /// <summary>There is no index to search yet.</summary>
    public static KnowledgeIndexException Preparing() =>
        new(KnowledgeIndexError.Preparing, "The document index is being prepared. Try again in a moment.");
}
