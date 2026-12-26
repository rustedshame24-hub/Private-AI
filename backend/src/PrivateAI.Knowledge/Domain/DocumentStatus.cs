namespace PrivateAI.Knowledge.Domain;

/// <summary>Where a document is in its life: just uploaded, searchable, or given up on.</summary>
public enum DocumentStatus
{
    /// <summary>Text is stored; chunks and embeddings are still being made in the background.</summary>
    Processing = 0,

    /// <summary>Every chunk is in the vector index, so the document can be searched.</summary>
    Ready = 1,

    /// <summary>Processing stopped; <see cref="KnowledgeDocument.FailureReason"/> says why.</summary>
    Failed = 2,
}
