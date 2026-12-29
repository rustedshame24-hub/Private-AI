using PrivateAI.Knowledge.Domain;
using PrivateAI.SharedKernel.Identity;

namespace PrivateAI.UnitTests.Domain;

public sealed class KnowledgeDocumentTests
{
    private const string SomeHash = "9f86d081884c7d659a2feaa0c55ad015a3bf4f1b2b0b822cd15d6c15b0f00a08";

    private static readonly DateTimeOffset UploadTime = new(2026, 12, 17, 9, 0, 0, TimeSpan.Zero);

    private static readonly DocumentSection[] SomeText = [new(pageNumber: 1, "Prosedur ganti mold.")];

    private static KnowledgeDocument Upload(
        string fileName = "sop-mold.pdf",
        DocumentKind kind = DocumentKind.Pdf,
        long sizeBytes = 2048,
        string contentHash = SomeHash,
        IReadOnlyList<DocumentSection>? sections = null) =>
        KnowledgeDocument.Upload(fileName, kind, sizeBytes, contentHash, sections ?? SomeText, UploadTime);

    // --- Uploading ---

    [Fact]
    public void Upload_records_who_uploaded_it_and_for_which_tenant()
    {
        var (owner, tenant) = (new UserId(Guid.NewGuid()), new TenantId(Guid.NewGuid()));

        var document = KnowledgeDocument.Upload(owner, tenant, "sop-mold.pdf", DocumentKind.Pdf, 2048, SomeHash, SomeText, UploadTime);

        Assert.Equal(owner, document.OwnerId);
        Assert.Equal(tenant, document.TenantId);
    }

    [Fact]
    public void Upload_creates_a_document_that_is_still_being_processed()
    {
        var document = Upload();

        Assert.Equal(DocumentStatus.Processing, document.Status);
        Assert.Equal(0, document.ChunkCount);
        Assert.Null(document.FailureReason);
        Assert.Null(document.ProcessedAt);
    }

    [Fact]
    public void Upload_keeps_file_details_and_extracted_text()
    {
        var document = Upload("Catatan Shift.md", DocumentKind.Markdown, 512);

        Assert.Equal("Catatan Shift.md", document.FileName);
        Assert.Equal(DocumentKind.Markdown, document.Kind);
        Assert.Equal(512, document.SizeBytes);
        Assert.Equal(SomeHash, document.ContentHash);
        Assert.Equal(SomeText, document.Sections);
        Assert.Equal(UploadTime, document.UploadedAt);
    }

    [Fact]
    public void Upload_assigns_a_time_ordered_id()
    {
        Assert.Equal(7, Upload().Id.Version);
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    public void Upload_rejects_a_blank_file_name(string fileName)
    {
        Assert.Throws<ArgumentException>(() => Upload(fileName: fileName));
    }

    [Fact]
    public void Upload_rejects_a_file_name_longer_than_the_maximum()
    {
        var tooLong = new string('a', KnowledgeDocument.MaxFileNameLength - 3) + ".md";

        Assert.Throws<ArgumentOutOfRangeException>(() => Upload(fileName: tooLong + "x"));
        Assert.Equal(tooLong, Upload(fileName: tooLong).FileName);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    public void Upload_rejects_an_empty_file(long sizeBytes)
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => Upload(sizeBytes: sizeBytes));
    }

    [Theory]
    [InlineData("")]
    [InlineData("abc")]
    [InlineData("9F86D081884C7D659A2FEAA0C55AD015A3BF4F1B2B0B822CD15D6C15B0F00A08")]
    [InlineData("zz86d081884c7d659a2feaa0c55ad015a3bf4f1b2b0b822cd15d6c15b0f00a08")]
    public void Upload_requires_a_lowercase_sha256_hex_hash(string contentHash)
    {
        Assert.Throws<ArgumentException>(() => Upload(contentHash: contentHash));
    }

    [Fact]
    public void Upload_requires_some_text()
    {
        Assert.Throws<ArgumentException>(() => Upload(sections: []));
    }

    [Fact]
    public void Upload_rejects_an_unknown_kind()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => Upload(kind: (DocumentKind)99));
    }

    // --- Sections ---

    [Fact]
    public void Section_without_page_number_is_allowed_for_formats_without_pages()
    {
        var section = new DocumentSection(pageNumber: null, "Isi file teks.");

        Assert.Null(section.PageNumber);
        Assert.Equal("Isi file teks.", section.Text);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-3)]
    public void Section_page_numbers_start_at_one(int pageNumber)
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => new DocumentSection(pageNumber, "Teks."));
    }

    [Theory]
    [InlineData("")]
    [InlineData(" \n\t ")]
    public void Section_must_contain_text(string text)
    {
        Assert.Throws<ArgumentException>(() => new DocumentSection(pageNumber: 1, text));
    }

    // --- Processing finished ---

    [Fact]
    public void MarkReady_records_chunk_count_and_time()
    {
        var document = Upload();
        var done = UploadTime.AddSeconds(40);

        document.MarkReady(chunkCount: 12, done);

        Assert.Equal(DocumentStatus.Ready, document.Status);
        Assert.Equal(12, document.ChunkCount);
        Assert.Equal(done, document.ProcessedAt);
        Assert.Null(document.FailureReason);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    public void MarkReady_needs_at_least_one_chunk(int chunkCount)
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => Upload().MarkReady(chunkCount, UploadTime));
    }

    [Fact]
    public void MarkFailed_records_the_reason_and_time()
    {
        var document = Upload();
        var failedAt = UploadTime.AddSeconds(5);

        document.MarkFailed("Embedding model is not installed.", failedAt);

        Assert.Equal(DocumentStatus.Failed, document.Status);
        Assert.Equal("Embedding model is not installed.", document.FailureReason);
        Assert.Equal(failedAt, document.ProcessedAt);
        Assert.Equal(0, document.ChunkCount);
    }

    [Fact]
    public void MarkFailed_shortens_a_very_long_reason()
    {
        var document = Upload();

        document.MarkFailed(new string('x', 2000), UploadTime);

        Assert.Equal(KnowledgeDocument.MaxFailureReasonLength, document.FailureReason!.Length);
    }

    [Theory]
    [InlineData("")]
    [InlineData("  ")]
    public void MarkFailed_requires_a_reason(string reason)
    {
        Assert.Throws<ArgumentException>(() => Upload().MarkFailed(reason, UploadTime));
    }

    [Fact]
    public void Ready_document_cannot_change_status_again()
    {
        var document = Upload();
        document.MarkReady(3, UploadTime);

        Assert.Throws<InvalidOperationException>(() => document.MarkReady(4, UploadTime));
        Assert.Throws<InvalidOperationException>(() => document.MarkFailed("late failure", UploadTime));
    }

    // --- Versions ---

    [Fact]
    public void A_document_of_its_own_is_the_first_version()
    {
        var document = Upload();

        Assert.Equal((1, null), (document.Version, document.ReplacesId));
    }

    [Fact]
    public void A_newer_version_gets_the_next_number_and_remembers_what_it_replaces()
    {
        var previous = new PreviousVersion(Guid.CreateVersion7(), 2);

        var document = KnowledgeDocument.Upload("sop-mold.pdf", DocumentKind.Pdf, 2048, SomeHash, SomeText, UploadTime, previous);

        Assert.Equal((3, previous.Id), (document.Version, document.ReplacesId));
        Assert.Equal(DocumentStatus.Processing, document.Status);
    }

    [Fact]
    public void A_ready_document_is_replaced_for_good()
    {
        var document = Upload();
        document.MarkReady(3, UploadTime);

        document.MarkReplaced();

        Assert.Equal(DocumentStatus.Replaced, document.Status);
        Assert.Equal(3, document.ChunkCount); // still in the index, until they are cleaned up
        Assert.Throws<InvalidOperationException>(document.MarkReplaced);
        Assert.Throws<InvalidOperationException>(() => document.MarkReady(4, UploadTime));
    }

    [Fact]
    public void A_document_that_was_never_in_force_cannot_be_replaced()
    {
        var failed = Upload();
        failed.MarkFailed("Vector store unavailable.", UploadTime);

        Assert.Throws<InvalidOperationException>(Upload().MarkReplaced);
        Assert.Throws<InvalidOperationException>(failed.MarkReplaced);
    }

    [Fact]
    public void Failed_document_cannot_change_status_again()
    {
        var document = Upload();
        document.MarkFailed("Vector store unavailable.", UploadTime);

        Assert.Throws<InvalidOperationException>(() => document.MarkReady(4, UploadTime));
        Assert.Throws<InvalidOperationException>(() => document.MarkFailed("again", UploadTime));
    }
}
