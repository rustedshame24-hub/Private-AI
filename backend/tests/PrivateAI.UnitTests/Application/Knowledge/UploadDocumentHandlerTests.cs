using System.Security.Cryptography;
using System.Text;
using PrivateAI.Knowledge.Application;
using PrivateAI.Knowledge.Application.UploadDocument;
using PrivateAI.Knowledge.Domain;
using PrivateAI.SharedKernel.Messaging;
using PrivateAI.UnitTests.Identity;

namespace PrivateAI.UnitTests.Application.Knowledge;

public sealed class UploadDocumentHandlerTests
{
    private static readonly DateTimeOffset T0 = new(2026, 12, 17, 9, 0, 0, TimeSpan.Zero);

    private static readonly byte[] PdfBytes = Encoding.ASCII.GetBytes("%PDF-1.7 fake pdf body");

    private readonly InMemoryKnowledgeDocumentRepository _repository = new();
    private readonly TestUser _user = TestUser.New();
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
        Assert.Equal([new UnfinishedDocument(saved.Id, _user.UserId, _user.TenantId, DocumentStatus.Processing)], _scheduler.Scheduled);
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

    // --- Rejected by its size (the file name is checked by UploadDocumentValidator) ---

    [Fact]
    public async Task Empty_file_is_rejected()
    {
        var invalid = await RefusedAsync("kosong.txt", []);

        Assert.Equal(new InvalidInput("file", "File is empty."), invalid);
        AssertNothingStored();
    }

    [Fact]
    public async Task File_larger_than_the_maximum_is_rejected()
    {
        var invalid = await RefusedAsync("besar.txt", new byte[_options.MaxUploadBytes + 1]);

        Assert.Equal(new InvalidInput("file", "File must be at most 1 KB."), invalid);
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

    // --- Versions ---

    [Theory]
    [InlineData("sop-mold.pdf")]
    [InlineData("SOP-Mold.PDF")]
    public async Task A_file_with_the_name_of_a_document_in_force_is_not_stored_until_the_user_says_what_it_is(string fileName)
    {
        var existing = SeedReady("sop-mold.pdf");

        var outcome = await UploadAsync(fileName, PdfBytes);

        Assert.Equal(existing.Id, Assert.IsType<SameFileName>(outcome).Existing.Id);
        Assert.Same(existing, Assert.Single(_repository.Documents));
        Assert.Equal(0, _extractor.CallCount);
        Assert.Empty(_scheduler.Scheduled);
    }

    [Fact]
    public async Task A_document_with_the_same_name_that_still_waits_to_be_processed_counts_too()
    {
        _repository.Seed(TestDocuments.Upload("sop-mold.pdf"));

        Assert.IsType<SameFileName>(await UploadAsync("sop-mold.pdf", PdfBytes));
    }

    [Fact]
    public async Task A_document_with_the_same_name_that_is_not_in_force_is_no_reason_to_ask()
    {
        var replaced = SeedReady("sop-mold.pdf");
        replaced.MarkReplaced();

        var accepted = Assert.IsType<DocumentAccepted>(await UploadAsync("sop-mold.pdf", PdfBytes)).Document;

        Assert.Equal((1, null), (accepted.Version, accepted.ReplacesId));
    }

    [Fact]
    public async Task Keeping_both_stores_a_document_of_its_own()
    {
        var existing = SeedReady("sop-mold.pdf");

        var accepted = Assert.IsType<DocumentAccepted>(await UploadAsync("sop-mold.pdf", PdfBytes, keepBoth: true)).Document;

        Assert.Equal((1, null), (accepted.Version, accepted.ReplacesId));
        Assert.Equal(DocumentStatus.Ready, existing.Status);
    }

    [Fact]
    public async Task A_newer_version_is_stored_next_to_the_older_one_which_stays_in_force()
    {
        var existing = SeedReady("sop-mold.pdf");

        var accepted = Assert.IsType<DocumentAccepted>(await UploadAsync("sop-mold-2027.pdf", PdfBytes, replaces: existing.Id)).Document;

        Assert.Equal((2, existing.Id), (accepted.Version, accepted.ReplacesId));
        Assert.Equal(DocumentStatus.Processing, accepted.Status);
        Assert.Equal(DocumentStatus.Ready, existing.Status);
        Assert.Equal(accepted.Id, Assert.Single(_scheduler.Scheduled).Id);
    }

    [Fact]
    public async Task Only_a_document_in_force_can_get_a_newer_version()
    {
        var processing = TestDocuments.Upload("diproses.pdf");
        _repository.Seed(processing);
        var replaced = SeedReady("lama.pdf");
        replaced.MarkReplaced();

        foreach (var id in new[] { processing.Id, replaced.Id, Guid.CreateVersion7() })
        {
            Assert.Equal(new DocumentNotReplaceable(id), await UploadAsync("sop-mold.pdf", PdfBytes, replaces: id));
        }

        Assert.Equal(2, _repository.Documents.Count);
        Assert.Equal(0, _extractor.CallCount);
    }

    [Fact]
    public async Task Two_newer_versions_at_once_are_not_both_stored()
    {
        var existing = SeedReady("sop-mold.pdf");
        _repository.SavedConcurrently = TestDocuments.NewVersionOf(existing);

        var outcome = await UploadAsync("sop-mold-2027.pdf", PdfBytes, replaces: existing.Id);

        Assert.Equal(new DocumentNotReplaceable(existing.Id), outcome);
        Assert.Empty(_scheduler.Scheduled);
    }

    /// <summary>Uploading an old file by mistake must not bring old rules back into force.</summary>
    [Fact]
    public async Task The_file_of_a_replaced_version_is_still_known()
    {
        await UploadAsync("sop-mold.pdf", PdfBytes);
        var old = Assert.Single(_repository.Documents);
        old.MarkReady(1, T0);
        old.MarkReplaced();

        var outcome = await UploadAsync("salinan.pdf", PdfBytes);

        Assert.Equal((old.Id, DocumentStatus.Replaced), (Assert.IsType<DuplicateDocument>(outcome).Existing.Id, old.Status));
    }

    private KnowledgeDocument SeedReady(string fileName)
    {
        var document = TestDocuments.Ready(fileName);
        _repository.Seed(document);
        return document;
    }

    [Fact]
    public async Task A_document_belongs_to_who_uploaded_it()
    {
        await UploadAsync("sop-mold.pdf", PdfBytes);

        var document = Assert.Single(_repository.Documents);
        Assert.Equal((_user.UserId, _user.TenantId), (document.OwnerId, document.TenantId));
    }

    private async Task<UploadDocumentOutcome> UploadAsync(string fileName, byte[] content, Guid? replaces = null, bool keepBoth = false) =>
        (await SendAsync(fileName, content, replaces, keepBoth)).Value;

    private async Task<InvalidInput?> RefusedAsync(string fileName, byte[] content) => (await SendAsync(fileName, content)).Invalid;

    private ValueTask<Validated<UploadDocumentOutcome>> SendAsync(
        string fileName, byte[] content, Guid? replaces = null, bool keepBoth = false) =>
        new UploadDocumentHandler(_repository, _repository, _user, _extractor, _scheduler, _options, _clock)
            .Handle(new UploadDocumentCommand(fileName, new MemoryStream(content), replaces, keepBoth), Ct);

    private void AssertNothingStored()
    {
        Assert.Empty(_repository.Documents);
        Assert.Equal(0, _repository.SaveCount);
        Assert.Empty(_scheduler.Scheduled);
    }
}
