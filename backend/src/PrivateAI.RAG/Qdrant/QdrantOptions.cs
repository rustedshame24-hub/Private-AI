using System.ComponentModel.DataAnnotations;

namespace PrivateAI.RAG.Qdrant;

/// <summary>Settings from the "Qdrant" section of appsettings.json (API key from user-secrets).</summary>
public sealed class QdrantOptions
{
    public const string SectionName = "Qdrant";

    /// <summary>Qdrant's gRPC address (port 6334), bound to 127.0.0.1 by docker-compose.</summary>
    [Required]
    public Uri Url { get; set; } = new("http://127.0.0.1:6334/");

    /// <summary>QDRANT_API_KEY from infrastructure/.env. Never put it in appsettings.json.</summary>
    [Required(ErrorMessage =
        "Qdrant:ApiKey is missing. For local development run scripts/set-api-secrets.ps1, which copies it from infrastructure/.env into .NET user-secrets.")]
    public string ApiKey { get; set; } = string.Empty;

    /// <summary>
    /// What the collections with document chunks are named after: each index the application builds is
    /// "knowledge_chunks_b" and a number, and the alias "knowledge_chunks_active" names the one in use.
    /// </summary>
    [Required]
    [RegularExpression("^[a-z0-9_]{1,40}$", ErrorMessage = "CollectionName may only contain a-z, 0-9 and _.")]
    public string CollectionName { get; set; } = "knowledge_chunks";

    /// <summary>The collection that finds earlier conversations. It has no text, and is made again from the database when it is lost.</summary>
    [Required]
    [RegularExpression("^[a-z0-9_]{1,40}$", ErrorMessage = "ConversationsCollectionName may only contain a-z, 0-9 and _.")]
    public string ConversationsCollectionName { get; set; } = "conversation_topics";

    /// <summary>
    /// Numbers per vector; must equal the embedding model's output (bge-m3: 1024, nomic-embed-text: 768).
    /// Change it together with the model; the index is then built again when the API starts.
    /// </summary>
    [Range(1, 65_536)]
    public int VectorSize { get; set; } = 1024;

    /// <summary>Longest wait for one Qdrant call.</summary>
    [Range(typeof(TimeSpan), "00:00:01", "00:05:00")]
    public TimeSpan RequestTimeout { get; set; } = TimeSpan.FromSeconds(30);
}
