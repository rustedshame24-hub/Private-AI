using PrivateAI.Knowledge.Contracts;

namespace PrivateAI.Knowledge.Application;

/// <summary>
/// Turns text into vectors whose distance reflects meaning. Implemented by an adapter in PrivateAI.AI
/// (today: an Ollama embedding model).
/// </summary>
/// <remarks>
/// Documents and questions have separate methods because some models (nomic-embed-text) expect each
/// to be marked differently; the adapter knows its model's convention, use cases do not.
/// </remarks>
public interface ITextEmbedder
{
    /// <summary>Embeds document chunks: one vector per text, in the same order.</summary>
    /// <exception cref="EmbeddingModelException">The model server is unreachable, lacks the model, or failed.</exception>
    Task<IReadOnlyList<ReadOnlyMemory<float>>> EmbedDocumentsAsync(
        IReadOnlyList<string> texts, CancellationToken cancellationToken);

    /// <summary>Embeds a search question.</summary>
    /// <exception cref="EmbeddingModelException">The model server is unreachable, lacks the model, or failed.</exception>
    Task<ReadOnlyMemory<float>> EmbedQueryAsync(string text, CancellationToken cancellationToken);
}
