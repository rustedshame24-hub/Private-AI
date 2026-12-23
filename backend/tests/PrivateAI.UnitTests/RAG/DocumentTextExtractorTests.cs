using System.Text;
using Microsoft.Extensions.Logging.Abstractions;
using PrivateAI.Domain.Knowledge;
using PrivateAI.RAG.Extraction;

namespace PrivateAI.UnitTests.RAG;

public sealed class DocumentTextExtractorTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Stream_that_cannot_seek_is_still_read()
    {
        var extractor = new DocumentTextExtractor([new PdfTextReader()], NullLogger<DocumentTextExtractor>.Instance);
        using var forwardOnly = new ForwardOnlyStream(TestFiles.Pdf(["Teks dari stream jaringan"]));

        var result = await extractor.ExtractAsync(DocumentKind.Pdf, forwardOnly, Ct);

        Assert.Contains("stream jaringan", ExtractionTestHelper.Sections(result)[0].Text, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Kind_without_a_reader_is_a_programming_error()
    {
        var extractor = new DocumentTextExtractor([new PlainTextReader()], NullLogger<DocumentTextExtractor>.Instance);

        await Assert.ThrowsAsync<ArgumentOutOfRangeException>(
            () => extractor.ExtractAsync(DocumentKind.Pdf, new MemoryStream(Encoding.UTF8.GetBytes("x")), Ct));
    }

    /// <summary>Like a network stream: can only be read forward, once.</summary>
    private sealed class ForwardOnlyStream(byte[] content) : MemoryStream(content)
    {
        public override bool CanSeek => false;

        public override long Position
        {
            get => throw new NotSupportedException();
            set => throw new NotSupportedException();
        }

        public override long Seek(long offset, SeekOrigin loc) => throw new NotSupportedException();
    }
}
