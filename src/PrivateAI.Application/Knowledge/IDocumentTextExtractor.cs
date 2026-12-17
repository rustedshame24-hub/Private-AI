using PrivateAI.Domain.Knowledge;

namespace PrivateAI.Application.Knowledge;

/// <summary>
/// Reads the text out of an uploaded file. Implemented in PrivateAI.RAG with one reader per format.
/// </summary>
public interface IDocumentTextExtractor
{
    /// <summary>
    /// Checks that the bytes really are a <paramref name="kind"/> file (the file name alone proves nothing)
    /// and extracts its text in reading order.
    /// </summary>
    /// <returns>
    /// <see cref="ExtractedText"/>, or <see cref="ExtractionFailed"/> when the file is damaged, protected,
    /// not what its name claims, or would be dangerous to open (for example a zip bomb).
    /// </returns>
    Task<TextExtractionResult> ExtractAsync(DocumentKind kind, Stream content, CancellationToken cancellationToken);
}

/// <summary>Result of <see cref="IDocumentTextExtractor.ExtractAsync"/>.</summary>
public abstract record TextExtractionResult;

/// <summary>The file was read. Sections may still be blank, for example scanned PDF pages.</summary>
public sealed record ExtractedText(IReadOnlyList<ExtractedSection> Sections) : TextExtractionResult;

/// <summary>The file could not be read.</summary>
/// <param name="Reason">Explanation the user can act on.</param>
public sealed record ExtractionFailed(string Reason) : TextExtractionResult;

/// <summary>Raw text of one page (PDF) or of the whole file (formats without pages).</summary>
public sealed record ExtractedSection(int? PageNumber, string Text);
