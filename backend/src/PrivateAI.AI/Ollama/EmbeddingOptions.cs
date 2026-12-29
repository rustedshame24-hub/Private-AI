using System.ComponentModel.DataAnnotations;
using PrivateAI.Knowledge.Application;

namespace PrivateAI.AI.Ollama;

/// <summary>Settings from the "Embedding" section of appsettings.json; validated when the API starts.</summary>
public sealed class EmbeddingOptions
{
    public const string SectionName = "Embedding";

    /// <summary>
    /// Ollama embedding model. After a change the index is built again when the API starts. bge-m3 because it
    /// found every Indonesian test passage at rank 1, where nomic-embed-text managed 70% (step 18 guide).
    /// </summary>
    [Required]
    public string Model { get; set; } = "bge-m3:567m";

    /// <summary>
    /// Text put before every document chunk. bge-m3 needs none; nomic-embed-text was trained with
    /// "search_document: ".
    /// </summary>
    public string DocumentPrefix { get; set; } = "";

    /// <summary>Text put before every search question (none for bge-m3, "search_query: " for nomic-embed-text).</summary>
    public string QueryPrefix { get; set; } = "";

    /// <summary>These settings as an index stores them.</summary>
    internal EmbeddingRecipe Recipe => new(Model, DocumentPrefix, QueryPrefix);

    /// <summary>
    /// Keeps the embedding model out of GPU memory. On a 6 GB GPU, bge-m3 and the 8B chat model do not
    /// fit together, so Ollama would unload one for the other on every question (+12-15 s). On the CPU
    /// a question takes about 0.1 s; indexing a full chunk about 1.2 s instead of 0.04 s.
    /// </summary>
    public bool CpuOnly { get; set; } = true;
}
