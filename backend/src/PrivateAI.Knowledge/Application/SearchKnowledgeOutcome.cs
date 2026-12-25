namespace PrivateAI.Knowledge.Application;

/// <summary>
/// Result of <see cref="SearchKnowledgeHandler.SearchAsync"/>. Bad input is returned as a value;
/// outages of the embedding model or the index are thrown.
/// </summary>
public abstract record SearchKnowledgeOutcome;

/// <summary>The search ran. An empty list means no document is relevant enough to the question.</summary>
public sealed record KnowledgeSearchCompleted(IReadOnlyList<KnowledgeSearchResult> Results) : SearchKnowledgeOutcome;

/// <summary>The input was rejected; the model was not asked.</summary>
/// <param name="Field">Request field at fault: "query" or "limit".</param>
/// <param name="Error">Explanation the user can act on.</param>
public sealed record InvalidSearchInput(string Field, string Error) : SearchKnowledgeOutcome;

/// <summary>A relevant chunk, with enough detail to cite its source.</summary>
/// <param name="DocumentId">Document the chunk comes from.</param>
/// <param name="FileName">That document's file name, shown as the source.</param>
/// <param name="PageNumber">Page the chunk starts on; <c>null</c> for formats without pages.</param>
/// <param name="ChunkIndex">Position of the chunk in the document, starting at 0.</param>
/// <param name="Text">The chunk's text.</param>
/// <param name="Score">Similarity to the question, from 0 to 1; higher is closer.</param>
public sealed record KnowledgeSearchResult(
    Guid DocumentId, string FileName, int? PageNumber, int ChunkIndex, string Text, double Score);
