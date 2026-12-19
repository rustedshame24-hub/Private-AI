using System.Text;
using DocumentFormat.OpenXml.Wordprocessing;
using PrivateAI.Domain.Knowledge;
using PrivateAI.RAG.Extraction;
using static PrivateAI.UnitTests.RAG.ExtractionTestHelper;

namespace PrivateAI.UnitTests.RAG;

public sealed class WordExtractionTests
{
    [Fact]
    public async Task Paragraphs_become_one_section_separated_by_blank_lines()
    {
        var docx = TestFiles.Docx(TestFiles.Paragraph("Kebijakan cuti"), TestFiles.Paragraph("Cuti tahunan 12 hari."));

        var section = Assert.Single(Sections(await ExtractAsync(DocumentKind.Word, docx)));

        Assert.Null(section.PageNumber);
        Assert.Equal("Kebijakan cuti\n\nCuti tahunan 12 hari.", section.Text);
    }

    [Fact]
    public async Task Tabs_and_line_breaks_inside_a_paragraph_are_kept()
    {
        var docx = TestFiles.Docx(TestFiles.Paragraph(new Text("Nama"), new TabChar(), new Text("Budi"), new Break(), new Text("Shift pagi")));

        var section = Assert.Single(Sections(await ExtractAsync(DocumentKind.Word, docx)));

        Assert.Equal("Nama\tBudi\nShift pagi", section.Text);
    }

    [Fact]
    public async Task Empty_paragraphs_do_not_add_extra_blank_lines()
    {
        var docx = TestFiles.Docx(TestFiles.Paragraph("Atas"), new Paragraph(), new Paragraph(), TestFiles.Paragraph("Bawah"));

        var section = Assert.Single(Sections(await ExtractAsync(DocumentKind.Word, docx)));

        Assert.Equal("Atas\n\nBawah", section.Text);
    }

    [Fact]
    public async Task Table_cells_are_read()
    {
        var table = new Table(new TableRow(
            new TableCell(TestFiles.Paragraph("Mesin")),
            new TableCell(TestFiles.Paragraph("Suhu 180"))));

        var section = Assert.Single(Sections(await ExtractAsync(DocumentKind.Word, TestFiles.Docx(table))));

        Assert.Contains("Mesin", section.Text, StringComparison.Ordinal);
        Assert.Contains("Suhu 180", section.Text, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Text_deleted_with_track_changes_is_left_out()
    {
        var paragraph = new Paragraph(
            new Run(new Text("Suhu ")),
            new DeletedRun(new Run(new DeletedText("200"))) { Id = "1", Author = "QA" },
            new Run(new Text("180")));

        var section = Assert.Single(Sections(await ExtractAsync(DocumentKind.Word, TestFiles.Docx(paragraph))));

        Assert.Equal("Suhu 180", section.Text);
    }

    [Fact]
    public async Task Old_doc_or_password_protected_file_is_rejected_with_advice()
    {
        // Old .doc files and encrypted .docx files are both OLE compound files, not ZIP packages.
        byte[] compoundFile = [0xD0, 0xCF, 0x11, 0xE0, 0xA1, 0xB1, 0x1A, 0xE1, 0x00, 0x00];

        var reason = Failure(await ExtractAsync(DocumentKind.Word, compoundFile));

        Assert.Contains(".docx", reason, StringComparison.Ordinal);
        Assert.Contains("password", reason, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task Zip_file_that_is_not_a_word_document_is_rejected()
    {
        var reason = Failure(await ExtractAsync(DocumentKind.Word, TestFiles.ZipWithoutWordDocument()));

        Assert.Contains("damaged", reason, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task Document_that_unpacks_to_too_much_data_is_rejected_as_a_possible_zip_bomb()
    {
        // 200 KB of one repeated letter compresses to almost nothing: the shape of a zip bomb.
        var docx = TestFiles.Docx(TestFiles.Paragraph(new string('a', 200_000)));

        var reason = Failure(await ExtractAsync(DocumentKind.Word, docx, new WordTextReader(maxUncompressedBytes: 100_000)));

        Assert.Contains("zip bomb", reason, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task Document_with_more_text_than_the_limit_is_rejected()
    {
        var docx = TestFiles.Docx(TestFiles.Paragraph(new string('a', 80)), TestFiles.Paragraph(new string('b', 80)));

        var reason = Failure(await ExtractAsync(DocumentKind.Word, docx, new WordTextReader(maxCharacters: 100)));

        Assert.Contains("100", reason, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Plain_text_with_a_docx_name_is_rejected()
    {
        var reason = Failure(await ExtractAsync(DocumentKind.Word, Encoding.UTF8.GetBytes("bukan dokumen")));

        Assert.Contains(".docx", reason, StringComparison.Ordinal);
    }
}
