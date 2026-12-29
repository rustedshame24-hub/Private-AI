namespace PrivateAI.Knowledge.Domain;

/// <summary>Where a document is in its life: just uploaded, searchable, given up on, replaced, or on its way out.</summary>
public enum DocumentStatus
{
    /// <summary>Text is stored; chunks and embeddings are still being made in the background.</summary>
    Processing = 0,

    /// <summary>Every chunk is in the vector index, so the document can be searched.</summary>
    Ready = 1,

    /// <summary>Processing stopped; <see cref="KnowledgeDocument.FailureReason"/> says why.</summary>
    Failed = 2,

    /// <summary>The user deleted it: hidden everywhere, while its chunks and then its text are removed in the background.</summary>
    Deleting = 3,

    /// <summary>A newer version is ready: kept in the list, but no longer searched.</summary>
    Replaced = 4,
}
