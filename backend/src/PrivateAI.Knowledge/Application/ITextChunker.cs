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

/// <summary>One searchable piece of a document. Pieces do not overlap: joined by their separators they give the text back.</summary>
/// <param name="Index">Position in the document, starting at 0.</param>
/// <param name="PageNumber">Page the chunk is on; <c>null</c> for formats without pages.</param>
/// <param name="Heading">The headings above it, outermost first; <c>null</c> when there are none. Not part of <paramref name="Text"/>.</param>
/// <param name="Separator">What stands between it and the chunk before it: a blank line, a line end, a space or nothing.</param>
/// <param name="Text">The chunk's text.</param>
public sealed record TextChunk(int Index, int? PageNumber, string? Heading, string Separator, string Text);
