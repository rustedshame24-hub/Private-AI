namespace PrivateAI.Chat.Application;

/// <summary>One message as the model sees it.</summary>
public sealed record ChatTurn(ChatRole Role, string Content);

/// <summary>
/// Who said a message, from the model's point of view. Unlike the domain's MessageRole it has
/// <see cref="System"/>: instructions the application gives the model, never stored as chat history.
/// </summary>
public enum ChatRole
{
    System = 0,
    User = 1,
    Assistant = 2,
}
