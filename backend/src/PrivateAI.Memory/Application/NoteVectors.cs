using PrivateAI.Memory.Domain;
using PrivateAI.SharedKernel.Search;

namespace PrivateAI.Memory.Application;

/// <summary>Says how much two texts are about the same, by the vectors that are kept with the notes.</summary>
public sealed class NoteVectors(ITextEmbedder embedder)
{
    private const int TextsPerRequest = 32;

    /// <summary>Gives every note a vector that has none, or one made with other settings. Answers whether any got one.</summary>
    /// <exception cref="EmbeddingModelException">The embedding model failed.</exception>
    internal async Task<bool> FillAsync(IEnumerable<MemoryNote> notes, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(notes);

        var recipe = Key(embedder.Recipe);
        var without = notes.Where(note => note.VectorRecipe != recipe).ToList();
        foreach (var part in without.Chunk(TextsPerRequest))
        {
            var vectors = await embedder.EmbedDocumentsAsync([.. part.Select(note => note.Text)], cancellationToken);
            foreach (var (note, vector) in part.Zip(vectors))
            {
                note.IsAbout(vector, recipe);
            }
        }

        return without.Count > 0;
    }

    /// <summary>The vector of something that is not a note yet, and how it was made.</summary>
    /// <exception cref="EmbeddingModelException">The embedding model failed.</exception>
    internal async Task<(float[] Vector, string Recipe)> OfNoteAsync(string text, CancellationToken cancellationToken) =>
        ((await embedder.EmbedDocumentsAsync([text], cancellationToken))[0].ToArray(), Key(embedder.Recipe));

    /// <exception cref="EmbeddingModelException">The embedding model failed.</exception>
    internal async Task<IReadOnlyList<float>> OfQuestionAsync(string question, CancellationToken cancellationToken) =>
        (await embedder.EmbedQueryAsync(question, embedder.Recipe, cancellationToken)).ToArray();

    /// <summary>1 for the same meaning, around 0.4 for texts that have nothing to do with each other.</summary>
    internal static double Likeness(IReadOnlyList<float> one, IReadOnlyList<float> other)
    {
        ArgumentNullException.ThrowIfNull(one);
        ArgumentNullException.ThrowIfNull(other);

        double product = 0, first = 0, second = 0;
        for (var index = 0; index < one.Count; index++)
        {
            product += one[index] * other[index];
            first += one[index] * one[index];
            second += other[index] * other[index];
        }

        return first == 0 || second == 0 ? 0 : product / Math.Sqrt(first * second);
    }

    /// <summary>The prefix is part of what was embedded, so a change of it is a change of the vector.</summary>
    private static string Key(EmbeddingRecipe recipe) =>
        recipe.DocumentPrefix.Length == 0 ? recipe.Model : $"{recipe.Model} {recipe.DocumentPrefix}";
}
