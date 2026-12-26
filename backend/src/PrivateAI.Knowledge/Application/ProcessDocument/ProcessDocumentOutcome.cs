namespace PrivateAI.Knowledge.Application.ProcessDocument;

/// <summary>Result of <see cref="ProcessDocumentCommand"/>, for the background worker to log.</summary>
public abstract record ProcessDocumentOutcome(Guid DocumentId);

/// <summary>Every chunk is indexed and the document is ready to search.</summary>
public sealed record DocumentIndexed(Guid DocumentId, int ChunkCount) : ProcessDocumentOutcome(DocumentId);

/// <summary>The document is marked failed; <paramref name="Cause"/> holds the details for the log.</summary>
/// <param name="DocumentId">The document that failed.</param>
/// <param name="Reason">What the user sees as the failure reason.</param>
/// <param name="Cause">The exception behind the failure, or <c>null</c> when the text itself was the problem.</param>
public sealed record DocumentProcessingFailed(Guid DocumentId, string Reason, Exception? Cause)
    : ProcessDocumentOutcome(DocumentId);

/// <summary>Nothing was done: the document is gone or already finished.</summary>
public sealed record DocumentProcessingSkipped(Guid DocumentId, string Reason) : ProcessDocumentOutcome(DocumentId);
