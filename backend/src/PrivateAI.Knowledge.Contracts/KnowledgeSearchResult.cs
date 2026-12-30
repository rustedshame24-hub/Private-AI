namespace PrivateAI.Knowledge.Contracts;

/// <summary>A relevant passage, with enough detail to cite its source.</summary>
/// <param name="DocumentId">Document the chunk comes from.</param>
/// <param name="FileName">That document's file name, shown as the source.</param>
/// <param name="PageNumber">Page the passage is on; <c>null</c> for formats without pages.</param>
/// <param name="ChunkIndex">Position in the document of the chunk that was found, starting at 0.</param>
/// <param name="Text">That chunk with the text around it, below its headings: what an answer is written from.</param>
/// <param name="Score">Similarity of the chunk to the question, from 0 to 1; higher is closer.</param>
/// <param name="Match">The chunk alone, below its headings: what made it similar.</param>
/// <param name="Version">Version of the document: 1, or one more than the document it replaced.</param>
/// <param name="UploadedAt">When that version was uploaded.</param>
public sealed record KnowledgeSearchResult(
    Guid DocumentId, string FileName, int? PageNumber, int ChunkIndex, string Text, double Score, string Match, int Version, DateTimeOffset UploadedAt);
