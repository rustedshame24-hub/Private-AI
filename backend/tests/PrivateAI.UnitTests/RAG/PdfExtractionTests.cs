using System.Text;
using PrivateAI.Knowledge.Domain;
using PrivateAI.RAG.Extraction;
using static PrivateAI.UnitTests.RAG.ExtractionTestHelper;

namespace PrivateAI.UnitTests.RAG;

public sealed class PdfExtractionTests
{
    [Fact]
    public async Task Each_page_becomes_a_section_with_its_page_number()
    {
        var pdf = TestFiles.Pdf(
            ["Prosedur ganti mold", "Matikan heater dulu."],
            ["Halaman dua berisi checklist."]);

        var sections = Sections(await ExtractAsync(DocumentKind.Pdf, pdf));

        Assert.Equal([1, 2], sections.Select(section => section.PageNumber));
        Assert.Contains("Prosedur ganti mold", sections[0].Text, StringComparison.Ordinal);
        Assert.Contains("Matikan heater dulu.", sections[0].Text, StringComparison.Ordinal);
        Assert.Contains("Halaman dua berisi checklist.", sections[1].Text, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Lines_of_a_page_stay_in_reading_order_on_separate_lines()
    {
        var pdf = TestFiles.Pdf(["Baris pertama", "Baris kedua", "Baris ketiga"]);

        var text = Assert.Single(Sections(await ExtractAsync(DocumentKind.Pdf, pdf))).Text;

        Assert.Equal(["Baris pertama", "Baris kedua", "Baris ketiga"], text.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries));
    }

    [Fact]
    public async Task Page_without_text_is_returned_empty_so_scanned_pages_can_be_detected()
    {
        var pdf = TestFiles.Pdf(["Sampul"], []);

        var sections = Sections(await ExtractAsync(DocumentKind.Pdf, pdf));

        Assert.Equal(2, sections.Count);
        Assert.True(string.IsNullOrWhiteSpace(sections[1].Text));
    }

    [Fact]
    public async Task File_that_is_not_a_pdf_is_rejected_even_with_a_pdf_name()
    {
        var result = await ExtractAsync(DocumentKind.Pdf, Encoding.UTF8.GetBytes("Ini file teks biasa, bukan PDF."));

        Assert.Contains("not a PDF", Failure(result), StringComparison.Ordinal);
    }

    [Fact]
    public async Task Damaged_pdf_is_rejected()
    {
        var damaged = Encoding.ASCII.GetBytes("%PDF-1.7\n1 0 obj << /Type /Catalog /Pages 9 0 R >>\ngarbage without xref");

        var result = await ExtractAsync(DocumentKind.Pdf, damaged);

        Assert.Contains("damaged", Failure(result), StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task Password_protected_pdf_is_rejected_with_advice()
    {
        var result = await ExtractAsync(DocumentKind.Pdf, TestFiles.PasswordProtectedPdf());

        Assert.Contains("password", Failure(result), StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task Pdf_with_more_text_than_the_limit_is_rejected()
    {
        var pdf = TestFiles.Pdf([new string('a', 80)], [new string('b', 80)]);

        var result = await ExtractAsync(DocumentKind.Pdf, pdf, new PdfTextReader(maxCharacters: 100));

        Assert.Contains("100", Failure(result), StringComparison.Ordinal);
    }

    [Fact]
    public async Task Reading_stops_when_cancelled()
    {
        using var cancelled = new CancellationTokenSource();
        await cancelled.CancelAsync();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(
            () => ExtractAsync(DocumentKind.Pdf, TestFiles.Pdf(["Teks"]), cancellationToken: cancelled.Token));
    }
}
