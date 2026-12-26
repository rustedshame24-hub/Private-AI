namespace PrivateAI.Knowledge.Contracts;

/// <summary>An expected failure of the vector index, as opposed to a bug in this application.</summary>
public sealed class KnowledgeIndexException : Exception
{
    public KnowledgeIndexException(string message, Exception? innerException = null)
        : base(message, innerException)
    {
    }
}
