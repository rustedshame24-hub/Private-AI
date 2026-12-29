using PrivateAI.Knowledge.Application;

namespace PrivateAI.TestSupport;

/// <summary>
/// Stand-in for the embedding model in API tests: one number per keyword plus a small constant, so texts
/// sharing a keyword score 1.0 and texts without one score about 0.1 (below MinRelevanceScore).
/// The tests then need neither Ollama nor its CPU time.
/// </summary>
public sealed class KeywordEmbedder(Exception? failure = null) : ITextEmbedder
{
    private const float Constant = 0.1f;

    private static readonly string[] Keywords = ["cuti", "lembur", "mold", "kebakaran", "sandi"];

    public static int Dimensions => Keywords.Length + 1;

    public EmbeddingRecipe Recipe { get; } = new("keywords", "", "");

    /// <summary>An embedder that throws, like Ollama being down.</summary>
    public static KeywordEmbedder Failing(Exception failure) => new(failure);

    public Task<IReadOnlyList<ReadOnlyMemory<float>>> EmbedDocumentsAsync(IReadOnlyList<string> texts, CancellationToken cancellationToken)
    {
        ThrowIfFailing();
        return Task.FromResult<IReadOnlyList<ReadOnlyMemory<float>>>([.. texts.Select(Embed)]);
    }

    public Task<ReadOnlyMemory<float>> EmbedQueryAsync(string text, EmbeddingRecipe recipe, CancellationToken cancellationToken)
    {
        ThrowIfFailing();
        return Task.FromResult(Embed(text));
    }

    private void ThrowIfFailing()
    {
        if (failure is not null)
        {
            throw failure;
        }
    }

    private static ReadOnlyMemory<float> Embed(string text)
    {
        var vector = new float[Dimensions];
        for (var i = 0; i < Keywords.Length; i++)
        {
            vector[i] = text.Contains(Keywords[i], StringComparison.OrdinalIgnoreCase) ? 1 : 0;
        }

        vector[^1] = Constant;
        var length = MathF.Sqrt(vector.Sum(value => value * value));
        return vector.Select(value => value / length).ToArray();
    }
}
