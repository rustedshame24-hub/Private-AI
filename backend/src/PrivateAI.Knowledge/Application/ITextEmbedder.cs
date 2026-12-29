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
    /// <summary>How documents are embedded with today's settings.</summary>
    EmbeddingRecipe Recipe { get; }

    /// <summary>Embeds document chunks: one vector per text, in the same order.</summary>
    /// <exception cref="EmbeddingModelException">The model server is unreachable, lacks the model, or failed.</exception>
    Task<IReadOnlyList<ReadOnlyMemory<float>>> EmbedDocumentsAsync(
        IReadOnlyList<string> texts, CancellationToken cancellationToken);

    /// <summary>Embeds a search question.</summary>
    /// <param name="text">The question.</param>
    /// <param name="recipe">How the index that is searched was made: not today's settings while a new one is being built.</param>
    /// <param name="cancellationToken">Cancels the request.</param>
    /// <exception cref="EmbeddingModelException">The model server is unreachable, lacks the model, or failed.</exception>
    Task<ReadOnlyMemory<float>> EmbedQueryAsync(string text, EmbeddingRecipe recipe, CancellationToken cancellationToken);
}
