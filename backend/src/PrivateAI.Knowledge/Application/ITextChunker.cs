using PrivateAI.Knowledge.Domain;

namespace PrivateAI.Knowledge.Application;

/// <summary>
/// Splits a document's text into chunks small enough to embed and to quote in a prompt.
/// Implemented in PrivateAI.RAG; the strategy may differ per format (Markdown has headings, PDF has pages).
/// </summary>
public interface ITextChunker
{
    /// <summary>The rules and sizes it splits by, in words that change whenever the same text would be split differently.</summary>
    string Rules { get; }

    /// <summary>Returns the chunks in reading order, numbered from 0.</summary>
    IReadOnlyList<TextChunk> Split(DocumentKind kind, IReadOnlyList<DocumentSection> sections);
}

/// <summary>One searchable piece of a document.</summary>
/// <param name="Index">Position in the document, starting at 0.</param>
/// <param name="PageNumber">Page the chunk starts on; <c>null</c> for formats without pages.</param>
/// <param name="Text">The chunk's text.</param>
public sealed record TextChunk(int Index, int? PageNumber, string Text);
