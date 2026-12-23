namespace PrivateAI.Application.Chat;

/// <summary>
/// A language model that writes the next reply in a chat. Implemented by an adapter in
/// PrivateAI.AI (today: Ollama), so use cases never depend on a specific model server.
/// </summary>
public interface IChatModel
{
    /// <summary>
    /// Streams the reply piece by piece: zero or more <see cref="ChatTextDelta"/> and, when tools were
    /// offered, <see cref="ChatToolCallRequested"/>, followed by exactly one <see cref="ChatCompleted"/>.
    /// </summary>
    /// <exception cref="ChatModelException">The model server is unreachable, lacks the model, or failed.</exception>
    /// <exception cref="OperationCanceledException">The caller cancelled, for example the user closed the page.</exception>
    IAsyncEnumerable<ChatStreamUpdate> StreamReplyAsync(ChatRequest request, CancellationToken cancellationToken);
}
