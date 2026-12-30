namespace PrivateAI.Knowledge.Application;

/// <summary>How the vectors of an index were made; a question must be embedded the same way to be compared with them.</summary>
/// <param name="Model">The embedding model.</param>
/// <param name="DocumentPrefix">Text put before every passage.</param>
/// <param name="QueryPrefix">Text put before every question.</param>
public sealed record EmbeddingRecipe(string Model, string DocumentPrefix, string QueryPrefix);

/// <summary>
/// Everything an index was built with, stored with the index. When the settings ask for another recipe, the index is built
/// again from the stored text of the documents (<see cref="BuildIndex.BuildIndexHandler"/>).
/// </summary>
/// <param name="Schema">What a passage in the index holds; see <see cref="CurrentSchema"/>.</param>
/// <param name="Embedding">How its vectors were made.</param>
/// <param name="Passages">The rules the documents were split by, as <see cref="ITextChunker.Rules"/> describes them.</param>
public sealed record IndexRecipe(int Schema, EmbeddingRecipe Embedding, string Passages)
{
    /// <summary>
    /// Raise it whenever <see cref="KnowledgeChunk"/> or the rules of <see cref="DocumentCodes"/> change, so that every index is
    /// built again. 1 was the index before R3, which did not store its recipe; 2 had no codes, and
    /// 3 could not be searched by words.
    /// </summary>
    public const int CurrentSchema = 4;

    private const int FirstWithCodes = 3;
    private const int FirstWithWords = 4;

    /// <summary>Whether its passages have the codes in them. An older index still answers while the new one is built.</summary>
    public bool HasCodes => Schema >= FirstWithCodes;

    /// <summary>Whether it can be searched by words.</summary>
    public bool HasWords => Schema >= FirstWithWords;

    /// <summary>The recipe today's settings ask for.</summary>
    public static IndexRecipe Of(ITextEmbedder embedder, ITextChunker chunker)
    {
        ArgumentNullException.ThrowIfNull(embedder);
        ArgumentNullException.ThrowIfNull(chunker);

        return new IndexRecipe(CurrentSchema, embedder.Recipe, chunker.Rules);
    }
}
