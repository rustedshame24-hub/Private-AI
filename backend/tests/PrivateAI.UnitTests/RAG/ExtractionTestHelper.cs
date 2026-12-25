using Microsoft.Extensions.Logging.Abstractions;
using PrivateAI.Knowledge.Application;
using PrivateAI.Knowledge.Domain;
using PrivateAI.RAG.Extraction;

namespace PrivateAI.UnitTests.RAG;

/// <summary>Runs the real extractor with the real readers, as the API will.</summary>
internal static class ExtractionTestHelper
{
    public static Task<TextExtractionResult> ExtractAsync(
        DocumentKind kind, byte[] content, IFormatTextReader? reader = null, CancellationToken? cancellationToken = null)
    {
        IFormatTextReader[] readers = reader is null
            ? [new PdfTextReader(), new WordTextReader(), new PlainTextReader()]
            : [reader];
        var extractor = new DocumentTextExtractor(readers, NullLogger<DocumentTextExtractor>.Instance);
        return extractor.ExtractAsync(
            kind, new MemoryStream(content, writable: false), cancellationToken ?? TestContext.Current.CancellationToken);
    }

    public static IReadOnlyList<ExtractedSection> Sections(TextExtractionResult result) =>
        Assert.IsType<ExtractedText>(result).Sections;

    public static string Failure(TextExtractionResult result) => Assert.IsType<ExtractionFailed>(result).Reason;
}
