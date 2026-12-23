namespace PrivateAI.Application.Knowledge;

/// <summary>Why the embedding model could not produce vectors.</summary>
public enum EmbeddingModelError
{
    /// <summary>The model server is not running or did not answer in time.</summary>
    Unavailable = 0,

    /// <summary>The embedding model is not installed on the model server.</summary>
    ModelNotFound = 1,

    /// <summary>The model server reported an error or sent something unusable.</summary>
    Failed = 2,
}

/// <summary>An expected failure of the embedding model, as opposed to a bug in this application.</summary>
public sealed class EmbeddingModelException : Exception
{
    public EmbeddingModelException(EmbeddingModelError error, string message, Exception? innerException = null)
        : base(message, innerException)
    {
        Error = error;
    }

    public EmbeddingModelError Error { get; }
}
