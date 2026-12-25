namespace PrivateAI.Knowledge.Application;

/// <summary>
/// Result of <see cref="UploadDocumentHandler.UploadAsync"/>. Expected problems are returned as values
/// instead of thrown, so the caller must handle each case.
/// </summary>
public abstract record UploadDocumentOutcome;

/// <summary>The text is stored and the document waits for background processing.</summary>
public sealed record DocumentAccepted(KnowledgeDocumentSummary Document) : UploadDocumentOutcome;

/// <summary>The request was rejected before the file was read: wrong type, no name, empty or too large.</summary>
/// <param name="Field">Request field at fault ("file").</param>
/// <param name="Error">Explanation the user can act on.</param>
public sealed record InvalidUpload(string Field, string Error) : UploadDocumentOutcome;

/// <summary>The file was read but cannot be used: damaged, protected, without text, or too long.</summary>
public sealed record UnreadableDocument(string Reason) : UploadDocumentOutcome;

/// <summary>A file with exactly the same content is already in the knowledge base.</summary>
public sealed record DuplicateDocument(KnowledgeDocumentSummary Existing) : UploadDocumentOutcome;
