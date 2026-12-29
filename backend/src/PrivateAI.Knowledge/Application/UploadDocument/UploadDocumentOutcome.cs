namespace PrivateAI.Knowledge.Application.UploadDocument;

/// <summary>
/// Result of <see cref="UploadDocumentCommand"/>. Expected problems are returned as values
/// instead of thrown, so the caller must handle each case.
/// </summary>
public abstract record UploadDocumentOutcome;

/// <summary>The text is stored and the document waits for background processing.</summary>
public sealed record DocumentAccepted(KnowledgeDocumentSummary Document) : UploadDocumentOutcome;

/// <summary>The file was read but cannot be used: damaged, protected, without text, or too long.</summary>
public sealed record UnreadableDocument(string Reason) : UploadDocumentOutcome;

/// <summary>A file with exactly the same content is already in the knowledge base, possibly as a version that was replaced.</summary>
public sealed record DuplicateDocument(KnowledgeDocumentSummary Existing) : UploadDocumentOutcome;

/// <summary>
/// Another document has the same file name, and the user did not say whether this is a newer version of it or a document of its own.
/// </summary>
public sealed record SameFileName(KnowledgeDocumentSummary Existing) : UploadDocumentOutcome;

/// <summary>
/// The document to replace is not in force: it is gone, replaced, failed or still being processed, or it is already getting a
/// newer version.
/// </summary>
public sealed record DocumentNotReplaceable(Guid DocumentId) : UploadDocumentOutcome;
