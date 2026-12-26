namespace PrivateAI.Chat.Application;

/// <summary>Why the model could not produce a reply. Lets the UI tell the user what to fix.</summary>
public enum ChatModelError
{
    /// <summary>The model server is not running or did not answer in time.</summary>
    Unavailable = 0,

    /// <summary>The requested model is not installed on the model server.</summary>
    ModelNotFound = 1,

    /// <summary>The model server reported an error or sent something unreadable.</summary>
    Failed = 2,
}

/// <summary>An expected failure of the model server, as opposed to a bug in this application.</summary>
public sealed class ChatModelException : Exception
{
    public ChatModelException(ChatModelError error, string message, Exception? innerException = null)
        : base(message, innerException)
    {
        Error = error;
    }

    public ChatModelError Error { get; }
}
