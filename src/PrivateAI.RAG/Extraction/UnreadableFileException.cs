namespace PrivateAI.RAG.Extraction;

/// <summary>An uploaded file cannot be read. The message is written for the user; the inner exception is for the log.</summary>
internal sealed class UnreadableFileException(string message, Exception? innerException = null)
    : Exception(message, innerException);
