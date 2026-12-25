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

/// <summary>A file with exactly the same content is already in the knowledge base.</summary>
public sealed record DuplicateDocument(KnowledgeDocumentSummary Existing) : UploadDocumentOutcome;
