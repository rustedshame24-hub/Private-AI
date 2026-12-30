using PrivateAI.Knowledge.Contracts;
using PrivateAI.Knowledge.Domain;
using PrivateAI.SharedKernel.Chat;

namespace PrivateAI.Knowledge.Application;

/// <summary>
/// Turns a document's stored text into chunks with vectors, batch by batch. Shared by processing one upload and building
/// the whole index again, so both make the same chunks.
/// Before each batch it waits while a chat reply is being written (see <see cref="ChatActivity"/>).
/// </summary>
public sealed class DocumentIndexer(ITextChunker chunker, ITextEmbedder embedder, ChatActivity chatActivity, KnowledgeOptions options)
{
    /// <summary>What an index must have been built with to hold the chunks made here.</summary>
    public IndexRecipe Recipe { get; } = IndexRecipe.Of(embedder, chunker);

    /// <param name="document">The document with its text.</param>
    /// <param name="store">Stores one batch of chunks.</param>
    /// <param name="cancellationToken">Stops between two batches.</param>
    /// <returns>How many chunks were stored; 0 when the text gives none.</returns>
    /// <exception cref="EmbeddingModelException">The embedding model is unavailable or sent something unusable.</exception>
    public async Task<int> IndexAsync(
        KnowledgeDocument document, Func<IReadOnlyList<KnowledgeChunk>, CancellationToken, Task> store, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(document);
        ArgumentNullException.ThrowIfNull(store);

        var chunks = chunker.Split(document.Kind, document.Sections);
        foreach (var batch in chunks.Chunk(options.EmbeddingBatchSize))
        {
            // The chat comes first: embedding on the CPU makes a reply many times slower.
            await chatActivity.WaitUntilIdleAsync(options.MaxChatPause, cancellationToken);
            var vectors = await EmbedAsync(document, batch, cancellationToken);
            await store(
                [.. batch.Zip(vectors, (chunk, vector) => new KnowledgeChunk(
                    document.TenantId,
                    document.OwnerId,
                    document.Id,
                    chunk,
                    vector,
                    DocumentCodes.KeysIn(NameOf(document), chunk.Heading, chunk.Text)))],
                cancellationToken);
        }

        return chunks.Count;
    }

    private async Task<IReadOnlyList<ReadOnlyMemory<float>>> EmbedAsync(
        KnowledgeDocument document, TextChunk[] batch, CancellationToken cancellationToken)
    {
        var vectors = await embedder.EmbedDocumentsAsync([.. batch.Select(chunk => WithTopic(document, chunk))], cancellationToken);
        if (vectors.Count != batch.Length)
        {
            // Zip would silently drop the chunks without a vector; fail loudly instead.
            throw new EmbeddingModelException(
                EmbeddingModelError.Failed,
                $"The embedding model returned {vectors.Count} vectors for {batch.Length} chunks.");
        }

        return vectors;
    }

    /// <summary>
    /// What the vector is made of: the chunk below its headings, or below the name of the file when it has none. A chunk in
    /// the middle of a section often does not say what it is about.
    /// </summary>
    private static string WithTopic(KnowledgeDocument document, TextChunk chunk) =>
        $"{chunk.Heading ?? NameOf(document).Replace('-', ' ').Replace('_', ' ')}\n\n{chunk.Text}";

    private static string NameOf(KnowledgeDocument document) => Path.GetFileNameWithoutExtension(document.FileName);
}
