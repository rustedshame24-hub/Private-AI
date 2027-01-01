using PrivateAI.API.Description;
using PrivateAI.Knowledge.Application;
using PrivateAI.Knowledge.Contracts;
using PrivateAI.Knowledge.Domain;

namespace PrivateAI.API.Knowledge;

/// <summary>The form of POST /api/knowledge/documents. Only describes it: the endpoint reads the form itself.</summary>
/// <param name="File">The PDF, DOCX, TXT or Markdown file.</param>
/// <param name="Replaces">Id of the document this file is a newer version of; left out for a document of its own.</param>
/// <param name="KeepBoth">true to keep a document with the same file name next to this one.</param>
internal sealed record UploadDocumentForm(IFormFile File, Guid? Replaces = null, bool? KeepBoth = null);

/// <summary>One document in the knowledge base; body of the upload answer and items of the list.</summary>
/// <param name="Kind">"pdf", "text", "markdown" or "word".</param>
/// <param name="Status">"processing", "ready", "failed", or "replaced" when a newer version is in force.</param>
/// <param name="Version">1, or one more than the document it replaces.</param>
/// <param name="ReplacesId">The document this one is a newer version of; null when there is none. It may be deleted since.</param>
internal sealed record KnowledgeDocumentResponse(
    Guid Id,
    string FileName,
    [Words("pdf", "text", "markdown", "word")] string Kind,
    long SizeBytes,
    [Words("processing", "ready", "failed", "replaced")] string Status,
    string? FailureReason,
    int ChunkCount,
    DateTimeOffset UploadedAt,
    DateTimeOffset? ProcessedAt,
    int Version,
    Guid? ReplacesId)
{
    public static KnowledgeDocumentResponse From(KnowledgeDocumentSummary document) =>
        new(
            document.Id,
            document.FileName,
            KindName(document.Kind),
            document.SizeBytes,
            StatusName(document.Status),
            document.FailureReason,
            document.ChunkCount,
            document.UploadedAt,
            document.ProcessedAt,
            document.Version,
            document.ReplacesId);

    // Spelled out so renaming an enum member can never silently change the API.
    public static string KindName(DocumentKind kind) => kind switch
    {
        DocumentKind.Pdf => "pdf",
        DocumentKind.PlainText => "text",
        DocumentKind.Markdown => "markdown",
        DocumentKind.Word => "word",
        _ => throw new ArgumentOutOfRangeException(nameof(kind), kind, "Unknown document kind."),
    };

    public static string StatusName(DocumentStatus status) => status switch
    {
        DocumentStatus.Processing => "processing",
        DocumentStatus.Ready => "ready",
        DocumentStatus.Failed => "failed",
        DocumentStatus.Replaced => "replaced",
        DocumentStatus.Deleting => throw new ArgumentOutOfRangeException(nameof(status), status, "A document being deleted is not shown."),
        _ => throw new ArgumentOutOfRangeException(nameof(status), status, "Unknown document status."),
    };
}

/// <summary>Answer of GET /api/knowledge/index.</summary>
/// <param name="State">"building", "waiting" (it failed and is tried again by itself) or "ready".</param>
/// <param name="Searchable">Whether the documents can be searched now: with the older index while a new one is built.</param>
/// <param name="DocumentsDone">Documents already in the index being built.</param>
/// <param name="DocumentsTotal">Documents it will have.</param>
/// <param name="Problem">Why it waits; null unless the state is "waiting".</param>
internal sealed record KnowledgeIndexResponse(
    [WordsOf<IndexState>] string State, bool Searchable, int DocumentsDone, int DocumentsTotal, string? Problem)
{
    public static KnowledgeIndexResponse From(IndexStatus status) =>
        new(StateName(status.State), status.Searchable, status.DocumentsDone, status.DocumentsTotal, status.Problem);

    private static string StateName(IndexState state) => state switch
    {
        IndexState.Building => "building",
        IndexState.Waiting => "waiting",
        IndexState.Ready => "ready",
        _ => throw new ArgumentOutOfRangeException(nameof(state), state, "Unknown index state."),
    };
}

/// <summary>Body of POST /api/knowledge/search.</summary>
/// <param name="Query">The question to look up.</param>
/// <param name="Limit">Most passages to return; the configured default when omitted.</param>
internal sealed record SearchKnowledgeRequest(string? Query, int? Limit);

/// <summary>Answer of POST /api/knowledge/search; empty when no document is relevant enough.</summary>
internal sealed record SearchKnowledgeResponse(IReadOnlyList<KnowledgeSearchResultResponse> Results);

/// <summary>A passage and where it comes from.</summary>
/// <param name="PageNumber">Page the passage starts on; null for formats without pages.</param>
/// <param name="Score">Similarity to the question, 0 to 1.</param>
/// <param name="Version">Version of the document: 1, or one more than the document it replaced.</param>
/// <param name="UploadedAt">When that version was uploaded.</param>
internal sealed record KnowledgeSearchResultResponse(
    Guid DocumentId, string FileName, int? PageNumber, int ChunkIndex, string Text, double Score, int Version, DateTimeOffset UploadedAt)
{
    public static KnowledgeSearchResultResponse From(KnowledgeSearchResult result) =>
        new(
            result.DocumentId,
            result.FileName,
            result.PageNumber,
            result.ChunkIndex,
            result.Text,
            result.Score,
            result.Version,
            result.UploadedAt);
}
