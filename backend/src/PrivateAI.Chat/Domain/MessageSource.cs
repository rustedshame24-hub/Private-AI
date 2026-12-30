namespace PrivateAI.Chat.Domain;

/// <summary>
/// A passage from the knowledge base that a reply was based on, numbered the way the model cites it ([1], [2]).
/// Stored with the reply, so the citations still make sense after the document changes or is deleted.
/// </summary>
/// <param name="Number">Citation number, starting at 1.</param>
/// <param name="DocumentId">Document the passage came from (it may have been deleted since).</param>
/// <param name="FileName">That document's file name, shown as the source.</param>
/// <param name="PageNumber">Page the passage starts on; <c>null</c> for formats without pages.</param>
/// <param name="ChunkIndex">Position of the passage in its document, starting at 0.</param>
/// <param name="Text">The passage exactly as the model saw it.</param>
/// <param name="Score">How close the passage was to the question, 0 to 1.</param>
/// <param name="Version">Version of the document that was read; <c>null</c> for replies saved before it was kept.</param>
/// <param name="UploadedAt">When that version was uploaded; <c>null</c> for replies saved before it was kept.</param>
public sealed record MessageSource(
    int Number,
    Guid DocumentId,
    string FileName,
    int? PageNumber,
    int ChunkIndex,
    string Text,
    double Score,
    int? Version = null,
    DateTimeOffset? UploadedAt = null)
{
    public int Number { get; } = Number >= 1
        ? Number
        : throw new ArgumentOutOfRangeException(nameof(Number), Number, "Citation numbers start at 1.");

    public string FileName { get; } = !string.IsNullOrWhiteSpace(FileName)
        ? FileName
        : throw new ArgumentException("A source needs a file name.", nameof(FileName));

    public int? PageNumber { get; } = PageNumber is null or >= 1
        ? PageNumber
        : throw new ArgumentOutOfRangeException(nameof(PageNumber), PageNumber, "Page numbers start at 1.");

    public int ChunkIndex { get; } = ChunkIndex >= 0
        ? ChunkIndex
        : throw new ArgumentOutOfRangeException(nameof(ChunkIndex), ChunkIndex, "Chunk positions start at 0.");

    public string Text { get; } = !string.IsNullOrWhiteSpace(Text)
        ? Text
        : throw new ArgumentException("A source needs the passage text.", nameof(Text));
}
