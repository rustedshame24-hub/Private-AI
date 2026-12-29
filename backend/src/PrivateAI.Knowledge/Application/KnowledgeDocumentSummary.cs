using PrivateAI.Knowledge.Domain;

namespace PrivateAI.Knowledge.Application;

/// <summary>
/// One row of the document list: everything about a document except its text. A read model,
/// so listing never loads megabytes of extracted text.
/// </summary>
public sealed record KnowledgeDocumentSummary(
    Guid Id,
    string FileName,
    DocumentKind Kind,
    long SizeBytes,
    DocumentStatus Status,
    string? FailureReason,
    int ChunkCount,
    DateTimeOffset UploadedAt,
    DateTimeOffset? ProcessedAt,
    int Version,
    Guid? ReplacesId)
{
    public static KnowledgeDocumentSummary From(KnowledgeDocument document)
    {
        ArgumentNullException.ThrowIfNull(document);

        return new KnowledgeDocumentSummary(
            document.Id,
            document.FileName,
            document.Kind,
            document.SizeBytes,
            document.Status,
            document.FailureReason,
            document.ChunkCount,
            document.UploadedAt,
            document.ProcessedAt,
            document.Version,
            document.ReplacesId);
    }
}
