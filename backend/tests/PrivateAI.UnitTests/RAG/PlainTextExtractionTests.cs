using System.Text;
using PrivateAI.Application.Knowledge;
using PrivateAI.Domain.Knowledge;
using static PrivateAI.UnitTests.RAG.ExtractionTestHelper;

namespace PrivateAI.UnitTests.RAG;

public sealed class PlainTextExtractionTests
{
    private const string Indonesian = "Suhu oven 180°C — cek tiap jam ✅ 😀\nBaris kedua.";

    [Fact]
    public async Task Utf8_text_becomes_one_section_without_page_number()
    {
        var result = await ExtractAsync(DocumentKind.PlainText, Encoding.UTF8.GetBytes(Indonesian));

        Assert.Equal([new ExtractedSection(null, Indonesian)], Sections(result));
    }

    [Fact]
    public async Task Markdown_is_read_as_text_with_its_markup()
    {
        var result = await ExtractAsync(DocumentKind.Markdown, Encoding.UTF8.GetBytes("# Judul\n\n- poin"));

        Assert.Equal("# Judul\n\n- poin", Assert.Single(Sections(result)).Text);
    }

    [Fact]
    public async Task Utf8_byte_order_mark_is_not_part_of_the_text()
    {
        byte[] content = [.. Encoding.UTF8.GetPreamble(), .. Encoding.UTF8.GetBytes("Halo")];

        var result = await ExtractAsync(DocumentKind.PlainText, content);

        Assert.Equal("Halo", Assert.Single(Sections(result)).Text);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Utf16_with_byte_order_mark_is_decoded(bool bigEndian)
    {
        // Notepad's "Unicode" option saves UTF-16 little endian with a byte order mark.
        var encoding = new UnicodeEncoding(bigEndian, byteOrderMark: true);
        byte[] content = [.. encoding.GetPreamble(), .. encoding.GetBytes(Indonesian)];

        var result = await ExtractAsync(DocumentKind.PlainText, content);

        Assert.Equal(Indonesian, Assert.Single(Sections(result)).Text);
    }

    [Fact]
    public async Task Text_in_an_old_windows_encoding_is_rejected_with_advice_to_save_as_utf8()
    {
        byte[] windows1252 = [0x43, 0x61, 0x66, 0xE9]; // "Café" in Windows-1252: 0xE9 alone is invalid UTF-8

        var result = await ExtractAsync(DocumentKind.PlainText, windows1252);

        Assert.Contains("UTF-8", Failure(result), StringComparison.Ordinal);
    }

    [Fact]
    public async Task Binary_file_renamed_to_txt_is_rejected()
    {
        byte[] zipHeader = [0x50, 0x4B, 0x03, 0x04, 0x14, 0x00, 0x00, 0x00, 0x08, 0x00];

        var result = await ExtractAsync(DocumentKind.PlainText, zipHeader);

        Assert.Contains("binary", Failure(result), StringComparison.OrdinalIgnoreCase);
    }
}
