using System.ComponentModel.DataAnnotations;

namespace PrivateAI.Knowledge.Application;

/// <summary>Settings from the "Knowledge" section of appsettings.json; validated when the API starts.</summary>
public sealed class KnowledgeOptions : IValidatableObject
{
    public const string SectionName = "Knowledge";

    /// <summary>Largest file a user may upload, in bytes (default 20 MB).</summary>
    [Range(1024, 104_857_600)]
    public int MaxUploadBytes { get; set; } = 20 * 1024 * 1024;

    /// <summary>
    /// Most text a document may contain after extraction. Stops a small file that expands into a huge
    /// text from filling the database and keeping the embedding model busy for hours.
    /// </summary>
    [Range(1000, 20_000_000)]
    public int MaxExtractedCharacters { get; set; } = 2_000_000;

    /// <summary>Longest search question, in characters.</summary>
    [Range(1, 8000)]
    public int MaxQueryLength { get; set; } = 2000;

    /// <summary>Chunks returned by a search when the caller does not ask for a number.</summary>
    [Range(1, 50)]
    public int DefaultSearchResults { get; set; } = 4;

    /// <summary>Most chunks a caller may ask for in one search.</summary>
    [Range(1, 50)]
    public int MaxSearchResults { get; set; } = 20;

    /// <summary>
    /// Longest passage given to the model: the chunk that was found with the text around it. Four of them fit in the context
    /// window next to the conversation.
    /// </summary>
    [Range(200, 8000)]
    public int MaxPassageCharacters { get; set; } = 1500;

    /// <summary>
    /// Similarity (0 to 1) a chunk needs to count as relevant. Below it the AI says the documents do not
    /// contain the answer instead of guessing. Measured, not guessed: see the Phase 3 search quality test.
    /// </summary>
    [Range(0.0, 1.0)]
    public double MinRelevanceScore { get; set; } = 0.5;

    /// <summary>
    /// Whether chunks that share rare words with the question are added after the most similar ones. Measured: names are found
    /// that meaning alone misses. Letting the words change the order made questions in other words worse, so they do not.
    /// </summary>
    public bool WordSearch { get; set; } = true;

    /// <summary>
    /// Similarity a chunk found by its words needs. Lower than <see cref="MinRelevanceScore"/>, or the word search would add
    /// nothing; much lower, and questions about nothing in the documents find something.
    /// </summary>
    [Range(0.0, 1.0)]
    public double MinWordMatchScore { get; set; } = 0.45;

    /// <summary>
    /// Chunks sent to the embedding model per request while processing a document. Small on purpose: a chat
    /// that starts during a batch shares the CPU until that batch ends (about 1.2 seconds per chunk on the
    /// CPU), and batching gains almost nothing on the CPU.
    /// </summary>
    [Range(1, 512)]
    public int EmbeddingBatchSize { get; set; } = 4;

    /// <summary>
    /// Longest time indexing waits for chat replies to finish before it carries on with the next batch anyway.
    /// See <see cref="Chat.ChatActivity"/>.
    /// </summary>
    [Range(typeof(TimeSpan), "00:00:01", "01:00:00")]
    public TimeSpan MaxChatPause { get; set; } = TimeSpan.FromMinutes(2);

    public IEnumerable<ValidationResult> Validate(ValidationContext validationContext)
    {
        if (DefaultSearchResults > MaxSearchResults)
        {
            yield return new ValidationResult(
                "DefaultSearchResults must not be larger than MaxSearchResults.", [nameof(DefaultSearchResults)]);
        }

        if (WordSearch && MinWordMatchScore > MinRelevanceScore)
        {
            yield return new ValidationResult(
                "MinWordMatchScore must not be higher than MinRelevanceScore: the word search would add nothing.", [nameof(MinWordMatchScore)]);
        }
    }
}
