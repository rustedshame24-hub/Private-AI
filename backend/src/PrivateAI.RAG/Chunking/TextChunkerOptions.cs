using System.ComponentModel.DataAnnotations;

namespace PrivateAI.RAG.Chunking;

/// <summary>Settings from the "Knowledge:Chunking" section of appsettings.json.</summary>
/// <remarks>
/// Sizes are in characters, not tokens: there is no tokenizer for the embedding model in .NET.
/// English and Indonesian average about 4 characters per token, so 1500 characters ≈ 375 tokens.
/// </remarks>
public sealed class TextChunkerOptions : IValidatableObject
{
    public const string SectionName = "Knowledge:Chunking";

    /// <summary>
    /// A chunk this long takes no further paragraph. Small, because the vector of a chunk about several topics is close to
    /// none of them. Shorter paragraphs are joined, as a line of a few words says too little.
    /// </summary>
    [Range(1, 8000)]
    public int EnoughCharacters { get; set; } = 150;

    /// <summary>Longest chunk; only a longer paragraph is cut, after a sentence or a line.</summary>
    [Range(200, 8000)]
    public int MaxChunkCharacters { get; set; } = 400;

    public IEnumerable<ValidationResult> Validate(ValidationContext validationContext)
    {
        if (EnoughCharacters > MaxChunkCharacters)
        {
            yield return new ValidationResult(
                "EnoughCharacters must not be more than MaxChunkCharacters.", [nameof(EnoughCharacters)]);
        }
    }
}
