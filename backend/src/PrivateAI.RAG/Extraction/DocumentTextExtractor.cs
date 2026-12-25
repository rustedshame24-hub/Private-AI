using Microsoft.Extensions.Logging;
using PrivateAI.Knowledge.Application;
using PrivateAI.Knowledge.Domain;

namespace PrivateAI.RAG.Extraction;

/// <summary>
/// Picks the reader for the claimed format and turns "cannot read this file" into a result the user
/// sees, while the technical cause goes to the log.
/// </summary>
internal sealed partial class DocumentTextExtractor(
    IEnumerable<IFormatTextReader> readers, ILogger<DocumentTextExtractor> logger) : IDocumentTextExtractor
{
    public async Task<TextExtractionResult> ExtractAsync(
        DocumentKind kind, Stream content, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(content);

        var reader = readers.FirstOrDefault(candidate => candidate.CanRead(kind))
            ?? throw new ArgumentOutOfRangeException(nameof(kind), kind, "No reader is registered for this document kind.");

        // PDF and ZIP readers jump around in the file, so they need a seekable stream.
        await using var seekable = content.CanSeek ? null : await CopyToMemoryAsync(content, cancellationToken);
        var source = seekable ?? content;
        source.Position = 0;

        try
        {
            return new ExtractedText(reader.Read(source, cancellationToken));
        }
        catch (UnreadableFileException exception)
        {
            LogUnreadable(logger, kind, exception.Message, exception.InnerException);
            return new ExtractionFailed(exception.Message);
        }
    }

    private static async Task<MemoryStream> CopyToMemoryAsync(Stream content, CancellationToken cancellationToken)
    {
        var copy = new MemoryStream();
        await content.CopyToAsync(copy, cancellationToken);
        return copy;
    }

    [LoggerMessage(Level = LogLevel.Information, Message = "Uploaded {Kind} file rejected: {Reason}")]
    private static partial void LogUnreadable(ILogger logger, DocumentKind kind, string reason, Exception? cause);
}
