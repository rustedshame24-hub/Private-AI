using PrivateAI.Knowledge.Application;
using PrivateAI.Knowledge.Domain;

namespace PrivateAI.RAG.Extraction;

/// <summary>Reads the text of one file format (strategy used by <see cref="DocumentTextExtractor"/>).</summary>
internal interface IFormatTextReader
{
    bool CanRead(DocumentKind kind);

    /// <summary>Checks the bytes are really this format and returns its text in reading order.</summary>
    /// <param name="content">The file, positioned at its start; always seekable.</param>
    /// <param name="cancellationToken">Stops long reads (big PDFs) between pages.</param>
    /// <exception cref="UnreadableFileException">The file is not this format, damaged, protected or too big.</exception>
    IReadOnlyList<ExtractedSection> Read(Stream content, CancellationToken cancellationToken);
}
