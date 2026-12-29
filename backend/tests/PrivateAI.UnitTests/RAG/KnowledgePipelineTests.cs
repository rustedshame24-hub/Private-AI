using Microsoft.Extensions.Logging.Abstractions;
using PrivateAI.Knowledge.Application;
using PrivateAI.Knowledge.Application.ProcessDocument;
using PrivateAI.Knowledge.Application.UploadDocument;
using PrivateAI.RAG.Chunking;
using PrivateAI.RAG.Extraction;
using PrivateAI.SharedKernel.Chat;
using PrivateAI.UnitTests.Application;
using PrivateAI.UnitTests.Application.Knowledge;
using PrivateAI.UnitTests.Identity;

namespace PrivateAI.UnitTests.RAG;

/// <summary>
/// The real readers and chunker behind the step 16 use cases: proves the pieces fit together.
/// Only storage, embedding and the index are fakes (they get real adapters in step 18).
/// </summary>
public sealed class KnowledgePipelineTests
{
    private readonly InMemoryKnowledgeDocumentRepository _repository = new();
    private readonly InMemoryKnowledgeIndex _index = new();
    private readonly RecordingProcessingScheduler _scheduler = new();
    private readonly FixedTimeProvider _clock = new(new DateTimeOffset(2026, 12, 17, 9, 0, 0, TimeSpan.Zero));
    private readonly KnowledgeOptions _options = new();

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Uploaded_pdf_ends_up_as_indexed_chunks_that_cite_their_pages()
    {
        var pdf = TestFiles.Pdf(
            ["SOP Ganti Mold", "1. Matikan heater dan tunggu 15 menit."],
            [],
            ["Checklist akhir: kencangkan semua baut."]);

        var accepted = Assert.IsType<DocumentAccepted>(await UploadAsync("sop-mold.pdf", pdf)).Document;
        var processed = await ProcessAsync(accepted.Id);

        Assert.Equal(new DocumentIndexed(accepted.Id, 2), processed);
        Assert.Equal([1, 3], _index.Chunks.Select(chunk => chunk.Content.PageNumber)); // the empty page 2 was dropped at upload
        Assert.Contains("Matikan heater", _index.Chunks[0].Content.Text, StringComparison.Ordinal);
        Assert.Contains("kencangkan semua baut", _index.Chunks[1].Content.Text, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Uploaded_markdown_is_chunked_by_its_headings()
    {
        var markdown = "# Persiapan\n\nSiapkan kunci torsi.\n\n# Pelaksanaan\n\nLepas mold lama."u8.ToArray();

        var accepted = Assert.IsType<DocumentAccepted>(await UploadAsync("panduan.md", markdown)).Document;
        await ProcessAsync(accepted.Id);

        Assert.Equal(
            [("Persiapan", "Siapkan kunci torsi."), ("Pelaksanaan", "Lepas mold lama.")],
            _index.Chunks.Select(chunk => (chunk.Content.Heading!, chunk.Content.Text)));
    }

    [Fact]
    public async Task Scanned_pdf_without_any_text_is_rejected_at_upload()
    {
        var outcome = await UploadAsync("scan.pdf", TestFiles.Pdf([], []));

        Assert.Contains("scanned", Assert.IsType<UnreadableDocument>(outcome).Reason, StringComparison.OrdinalIgnoreCase);
        Assert.Empty(_repository.Documents);
    }

    [Fact]
    public async Task Text_file_renamed_to_pdf_is_rejected_at_upload()
    {
        var outcome = await UploadAsync("laporan.pdf", "hanya teks"u8.ToArray());

        Assert.Contains("not a PDF", Assert.IsType<UnreadableDocument>(outcome).Reason, StringComparison.Ordinal);
    }

    private async Task<UploadDocumentOutcome> UploadAsync(string fileName, byte[] content)
    {
        var extractor = new DocumentTextExtractor(
            [new PdfTextReader(), new WordTextReader(), new PlainTextReader()], NullLogger<DocumentTextExtractor>.Instance);
        var result = await new UploadDocumentHandler(_repository, _repository, TestUser.BuiltIn, extractor, _scheduler, _options, _clock)
            .Handle(new UploadDocumentCommand(fileName, new MemoryStream(content)), Ct);
        return result.Value;
    }

    private async Task<ProcessDocumentOutcome> ProcessAsync(Guid documentId) =>
        await new ProcessDocumentHandler(
                _repository,
                _repository,
                new DocumentIndexer(new TextChunker(new TextChunkerOptions()), new FakeTextEmbedder(), new ChatActivity(), _options),
                _index,
                new RecordingProcessingScheduler(),
                _clock)
            .Handle(new ProcessDocumentCommand(documentId), Ct);
}
