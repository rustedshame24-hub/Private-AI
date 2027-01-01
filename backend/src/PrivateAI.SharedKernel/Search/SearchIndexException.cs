namespace PrivateAI.SharedKernel.Search;

/// <summary>Why a vector index could not be searched or changed.</summary>
public enum SearchIndexError
{
    /// <summary>The index server is not running, did not answer in time, or refused the request.</summary>
    Unavailable = 0,

    /// <summary>The first index is still being built; it can be searched when that is finished.</summary>
    Preparing = 1,
}

/// <summary>An expected failure of a vector index, as opposed to a bug in this application.</summary>
public sealed class SearchIndexException : Exception
{
    public SearchIndexException(string message, Exception? innerException = null)
        : base(message, innerException)
    {
    }

    public SearchIndexException(SearchIndexError error, string message)
        : base(message) => Error = error;

    public SearchIndexError Error { get; }
}
