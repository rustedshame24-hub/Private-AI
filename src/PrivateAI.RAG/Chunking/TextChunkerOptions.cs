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

    /// <summary>Longest chunk. Small enough to stay precise, large enough to keep a thought together.</summary>
    [Range(200, 8000)]
    public int MaxChunkCharacters { get; set; } = 1500;

    /// <summary>
    /// Text repeated from the end of one chunk at the start of the next, so a sentence near a cut
    /// is still found with its context. Only whole sentences or lines are repeated.
    /// </summary>
    [Range(0, 2000)]
    public int OverlapCharacters { get; set; } = 200;

    public IEnumerable<ValidationResult> Validate(ValidationContext validationContext)
    {
        if (OverlapCharacters * 2 >= MaxChunkCharacters)
        {
            yield return new ValidationResult(
                "OverlapCharacters must be less than half of MaxChunkCharacters.", [nameof(OverlapCharacters)]);
        }
    }
}
