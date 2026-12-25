using System.Security.Cryptography;
using System.Text;
using PrivateAI.Knowledge.Application;
using PrivateAI.Knowledge.Domain;

namespace PrivateAI.UnitTests.Application.Knowledge;

public sealed class UploadDocumentHandlerTests
{
    private static readonly DateTimeOffset T0 = new(2026, 12, 17, 9, 0, 0, TimeSpan.Zero);

    private static readonly byte[] PdfBytes = Encoding.ASCII.GetBytes("%PDF-1.7 fake pdf body");

    private readonly InMemoryKnowledgeDocumentRepository _repository = new();
    private readonly RecordingProcessingScheduler _scheduler = new();
    private readonly FixedTimeProvider _clock = new(T0);
    private readonly KnowledgeOptions _options = new() { MaxUploadBytes = 1024, MaxExtractedCharacters = 1000 };

    private ScriptedTextExtractor _extractor = ScriptedTextExtractor.Returning(new ExtractedSection(1, "Prosedur ganti mold."));

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    // --- Accepted upload ---

    [Fact]
    public async Task Accepted_file_is_saved_as_processing_and_scheduled_for_background_processing()
    {
        var outcome = await UploadAsync("sop-mold.pdf", PdfBytes);

        var accepted = Assert.IsType<DocumentAccepted>(outcome).Document;
        var saved = Assert.Single(_repository.Documents);
        Assert.Equal(saved.Id, accepted.Id);
        Assert.Equal(DocumentStatus.Processing, accepted.Status);
        Assert.Equal("sop-mold.pdf", saved.FileName);
        Assert.Equal(DocumentKind.Pdf, saved.Kind);
        Assert.Equal(PdfBytes.Length, saved.SizeBytes);
        Assert.Equal(T0, saved.UploadedAt);
        Assert.Equal([new DocumentSection(1, "Prosedur ganti mold.")], saved.Sections);
        Assert.Equal([saved.Id], _scheduler.Scheduled);
    }

    [Fact]
    public async Task Content_hash_is_the_sha256_of_the_uploaded_bytes()
    {
        await UploadAsync("sop-mold.pdf", PdfBytes);

        Assert.Equal(Convert.ToHexStringLower(SHA256.HashData(PdfBytes)), Assert.Single(_repository.Documents).ContentHash);
    }

    [Fact]
    public async Task Extractor_reads_exactly_the_uploaded_bytes_as_the_kind_of_the_file_name()
    {
        await UploadAsync("sop-mold.pdf", PdfBytes);

        Assert.Equal(DocumentKind.Pdf, _extractor.LastKind);
        Assert.Equal(PdfBytes, _extractor.LastContent);
    }

    [Theory]
    [InlineData("laporan.pdf", DocumentKind.Pdf)]
    [InlineData("LAPORAN.PDF", DocumentKind.Pdf)]
    [InlineData("catatan.txt", DocumentKind.PlainText)]
    [InlineData("README.md", DocumentKind.Markdown)]
    [InlineData("panduan.markdown", DocumentKind.Markdown)]
    [InlineData("kebijakan.docx", DocumentKind.Word)]
    public async Task Supported_extensions_decide_the_document_kind(string fileName, DocumentKind expected)
    {
        await UploadAsync(fileName, PdfBytes);

        Assert.Equal(expected, _extractor.LastKind);
    }

    [Theory]
    [InlineData(@"C:\Users\budi\Documents\sop-mold.pdf")]
    [InlineData("../../etc/sop-mold.pdf")]
    [InlineData("  sop-mold.pdf  ")]
    [InlineData("sop\u0000-mold.pdf")]
    public async Task Only_a_clean_file_name_is_kept_as_the_label(string fileName)
    {
        await UploadAsync(fileName, PdfBytes);

        Assert.Equal("sop-mold.pdf", Assert.Single(_repository.Documents).FileName);
    }

    [Fact]
    public async Task File_of_exactly_the_maximum_size_is_accepted()
    {
        var outcome = await UploadAsync("besar.txt", new byte[_options.MaxUploadBytes]);

        Assert.IsType<DocumentAccepted>(outcome);
    }

    // --- Text clean-up ---

    [Fact]
    public async Task Extracted_text_is_cleaned_before_it_is_stored()
    {
        _extractor = ScriptedTextExtractor.Returning(
            new ExtractedSection(1, "Baris satu\r\nBaris\u0000 dua\rBaris tiga\u0007  \n"),
            new ExtractedSection(2, "Kolom\tA \uD800rusak"));

        await UploadAsync("sop-mold.pdf", PdfBytes);

        DocumentSection[] expected =
        [
            new(1, "Baris satu\nBaris dua\nBaris tiga"),
            new(2, "Kolom\tA rusak"),
        ];
        Assert.Equal(expected, Assert.Single(_repository.Documents).Sections);
    }

    [Fact]
    public async Task Emoji_and_non_latin_text_survive_the_clean_up()
    {
        const string text = "Status mesin 😀 OK — 日本語 𠀋 Ελληνικά";
        _extractor = ScriptedTextExtractor.Returning(new ExtractedSection(null, text));

        await UploadAsync("catatan.txt", PdfBytes);

        Assert.Equal(text, Assert.Single(Assert.Single(_repository.Documents).Sections).Text);
    }

    [Fact]
    public async Task Blank_pages_are_dropped_and_page_numbers_are_kept()
    {
        _extractor = ScriptedTextExtractor.Returning(
            new ExtractedSection(1, "Sampul"),
            new ExtractedSection(2, "  \n\u0000 "),
            new ExtractedSection(3, "Isi"));

        await UploadAsync("sop-mold.pdf", PdfBytes);

        Assert.Equal([1, 3], Assert.Single(_repository.Documents).Sections.Select(section => section.PageNumber));
    }

    // --- Rejected before reading the content ---

    [Theory]
    [InlineData("laporan.doc")]
    [InlineData("data.xlsx")]
    [InlineData("setup.exe")]
    [InlineData("sop-mold.pdf.exe")]
    [InlineData("tanpa-ekstensi")]
    public async Task Unsupported_file_type_is_rejected(string fileName)
    {
        var outcome = await UploadAsync(fileName, PdfBytes);

        var invalid = Assert.IsType<InvalidUpload>(outcome);
        Assert.Equal("file", invalid.Field);
        Assert.Contains(".pdf", invalid.Error, StringComparison.Ordinal);
        AssertNothingStored();
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData(@"C:\folder\")]
    public async Task Missing_file_name_is_rejected(string? fileName)
    {
        var outcome = await UploadAsync(fileName, PdfBytes);

        Assert.Equal("file", Assert.IsType<InvalidUpload>(outcome).Field);
        AssertNothingStored();
    }

    [Fact]
    public async Task Too_long_file_name_is_rejected()
    {
        var fileName = new string('a', KnowledgeDocument.MaxFileNameLength) + ".pdf";

        var outcome = await UploadAsync(fileName, PdfBytes);

        Assert.Equal("file", Assert.IsType<InvalidUpload>(outcome).Field);
        AssertNothingStored();
    }

    [Fact]
    public async Task Empty_file_is_rejected()
    {
        var outcome = await UploadAsync("kosong.txt", []);

        Assert.Equal("file", Assert.IsType<InvalidUpload>(outcome).Field);
        AssertNothingStored();
    }

    [Fact]
    public async Task File_larger_than_the_maximum_is_rejected()
    {
        var outcome = await UploadAsync("besar.txt", new byte[_options.MaxUploadBytes + 1]);

        var invalid = Assert.IsType<InvalidUpload>(outcome);
        Assert.Contains("1 KB", invalid.Error, StringComparison.Ordinal);
        AssertNothingStored();
    }

    [Fact]
    public async Task Same_file_uploaded_again_is_reported_as_duplicate_without_reading_it()
    {
        var first = Assert.IsType<DocumentAccepted>(await UploadAsync("sop-mold.pdf", PdfBytes)).Document;
        _extractor = ScriptedTextExtractor.Returning(new ExtractedSection(1, "Teks lain"));

        var outcome = await UploadAsync("salinan-sop.pdf", PdfBytes);

        Assert.Equal(first.Id, Assert.IsType<DuplicateDocument>(outcome).Existing.Id);
        Assert.Equal(0, _extractor.CallCount);
        Assert.Single(_repository.Documents);
        Assert.Single(_scheduler.Scheduled);
    }

    // --- Rejected after reading the content ---

    [Fact]
    public async Task Unreadable_file_is_rejected_with_the_extractor_reason()
    {
        _extractor = ScriptedTextExtractor.Failing("The file is not a valid PDF.");

        var outcome = await UploadAsync("sop-mold.pdf", PdfBytes);

        Assert.Equal("The file is not a valid PDF.", Assert.IsType<UnreadableDocument>(outcome).Reason);
        AssertNothingStored();
    }

    [Fact]
    public async Task File_without_any_text_is_rejected_and_mentions_scanned_documents()
    {
        _extractor = ScriptedTextExtractor.Returning(new ExtractedSection(1, " "), new ExtractedSection(2, "\n\t"));

        var outcome = await UploadAsync("scan.pdf", PdfBytes);

        Assert.Contains("scanned", Assert.IsType<UnreadableDocument>(outcome).Reason, StringComparison.OrdinalIgnoreCase);
        AssertNothingStored();
    }

    [Fact]
    public async Task File_with_too_much_text_is_rejected()
    {
        _extractor = ScriptedTextExtractor.Returning(
            new ExtractedSection(1, new string('a', 600)),
            new ExtractedSection(2, new string('b', 401)));

        var outcome = await UploadAsync("buku.pdf", PdfBytes);

        Assert.Contains("1,000", Assert.IsType<UnreadableDocument>(outcome).Reason, StringComparison.Ordinal);
        AssertNothingStored();
    }

    [Fact]
    public async Task Same_file_saved_by_a_parallel_upload_is_reported_as_duplicate()
    {
        var winner = KnowledgeDocument.Upload(
            "dari-tab-lain.pdf", DocumentKind.Pdf, PdfBytes.Length,
            Convert.ToHexStringLower(SHA256.HashData(PdfBytes)), [new DocumentSection(1, "Teks")], T0);
        _repository.SavedConcurrently = winner;

        var outcome = await UploadAsync("sop-mold.pdf", PdfBytes);

        Assert.Equal(winner.Id, Assert.IsType<DuplicateDocument>(outcome).Existing.Id);
        Assert.Empty(_scheduler.Scheduled);
    }

    private Task<UploadDocumentOutcome> UploadAsync(string? fileName, byte[] content) =>
        new UploadDocumentHandler(_repository, _extractor, _scheduler, _options, _clock)
            .UploadAsync(new UploadDocumentCommand(fileName, new MemoryStream(content)), Ct);

    private void AssertNothingStored()
    {
        Assert.Empty(_repository.Documents);
        Assert.Equal(0, _repository.SaveCount);
        Assert.Empty(_scheduler.Scheduled);
    }
}
