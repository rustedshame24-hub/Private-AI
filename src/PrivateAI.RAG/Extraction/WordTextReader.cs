using System.Globalization;
using System.IO.Compression;
using System.Text;
using DocumentFormat.OpenXml;
using DocumentFormat.OpenXml.Packaging;
using DocumentFormat.OpenXml.Wordprocessing;
using PrivateAI.Application.Knowledge;
using PrivateAI.Domain.Knowledge;

namespace PrivateAI.RAG.Extraction;

/// <summary>
/// Reads the body text of .docx files (Open XML SDK). Headers, footers, comments and text deleted with
/// track changes are left out. A .docx is a ZIP file, so it is checked for zip bombs before it is opened.
/// </summary>
internal sealed class WordTextReader(
    long maxUncompressedBytes = ExtractionLimits.MaxUncompressedBytes,
    int maxCharacters = ExtractionLimits.MaxCharacters) : IFormatTextReader
{
    private const int MaxZipEntries = 10_000;
    private const string ParagraphBreak = "\n\n";

    private const string NotDocx =
        "The file is not a Word .docx document. Old .doc files and password-protected documents are not supported: " +
        "save it as .docx without a password and upload it again.";
    private const string Damaged = "The Word document is damaged or is not a Word document.";
    private const string ZipBomb =
        "The Word document unpacks to far more data than a normal document, so it was not opened (zip bomb protection).";

    private static ReadOnlySpan<byte> ZipSignature => [0x50, 0x4B, 0x03, 0x04];

    public bool CanRead(DocumentKind kind) => kind == DocumentKind.Word;

    public IReadOnlyList<ExtractedSection> Read(Stream content, CancellationToken cancellationToken)
    {
        if (!HasZipSignature(content))
        {
            throw new UnreadableFileException(NotDocx);
        }

        try
        {
            EnsureNotZipBomb(content);
            using var document = WordprocessingDocument.Open(
                content, isEditable: false, new OpenSettings { MaxCharactersInPart = maxUncompressedBytes });
            var body = document.MainDocumentPart ?? throw new UnreadableFileException(Damaged);
            return [new ExtractedSection(PageNumber: null, ReadBodyText(body, cancellationToken))];
        }
        catch (Exception exception) when (exception is not (UnreadableFileException or OperationCanceledException))
        {
            throw new UnreadableFileException(Damaged, exception);
        }
    }

    /// <summary>Streams through the body (no full document tree in memory) collecting paragraph text.</summary>
    private string ReadBodyText(MainDocumentPart body, CancellationToken cancellationToken)
    {
        var text = new StringBuilder();
        var paragraph = new StringBuilder();
        using var reader = OpenXmlReader.Create(body);
        while (reader.Read())
        {
            if (reader.IsStartElement)
            {
                AppendRunContent(reader, paragraph);
            }
            else if (reader.IsEndElement && reader.ElementType == typeof(Paragraph))
            {
                cancellationToken.ThrowIfCancellationRequested();
                AppendParagraph(text, paragraph);
            }
        }

        return text.ToString();
    }

    private static void AppendRunContent(OpenXmlReader reader, StringBuilder paragraph)
    {
        // Only w:t is visible text; w:delText (deleted) and w:instrText (field codes) are not.
        if (reader.ElementType == typeof(Text))
        {
            paragraph.Append(reader.GetText());
        }
        else if (reader.ElementType == typeof(TabChar))
        {
            paragraph.Append('\t');
        }
        else if (reader.ElementType == typeof(Break) || reader.ElementType == typeof(CarriageReturn))
        {
            paragraph.Append('\n');
        }
    }

    private void AppendParagraph(StringBuilder text, StringBuilder paragraph)
    {
        if (!string.IsNullOrWhiteSpace(paragraph.ToString()))
        {
            if (text.Length > 0)
            {
                text.Append(ParagraphBreak);
            }

            text.Append(paragraph);
            if (text.Length > maxCharacters)
            {
                throw new UnreadableFileException(string.Create(
                    CultureInfo.InvariantCulture,
                    $"The Word document has more than {maxCharacters:N0} characters of text. Split it into smaller files."));
            }
        }

        paragraph.Clear();
    }

    /// <summary>
    /// Rejects packages whose entries claim to unpack to more than the limit. A lying header is caught
    /// later by <see cref="OpenSettings.MaxCharactersInPart"/> while the body is read.
    /// </summary>
    private void EnsureNotZipBomb(Stream content)
    {
        using (var zip = new ZipArchive(content, ZipArchiveMode.Read, leaveOpen: true))
        {
            if (zip.Entries.Count > MaxZipEntries || zip.Entries.Sum(entry => entry.Length) > maxUncompressedBytes)
            {
                throw new UnreadableFileException(ZipBomb);
            }
        }

        content.Position = 0;
    }

    private static bool HasZipSignature(Stream content)
    {
        Span<byte> start = stackalloc byte[ZipSignature.Length];
        var read = content.ReadAtLeast(start, start.Length, throwOnEndOfStream: false);
        content.Position = 0;
        return start[..read].SequenceEqual(ZipSignature);
    }
}
