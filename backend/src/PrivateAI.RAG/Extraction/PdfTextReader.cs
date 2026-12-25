using System.Globalization;
using PrivateAI.Knowledge.Application;
using PrivateAI.Knowledge.Domain;
using UglyToad.PdfPig;
using UglyToad.PdfPig.DocumentLayoutAnalysis.TextExtractor;
using UglyToad.PdfPig.Exceptions;

namespace PrivateAI.RAG.Extraction;

/// <summary>Reads PDF text page by page (PdfPig), in reading order, so answers can cite the page.</summary>
/// <remarks>No OCR: a scanned page yields empty text, which the upload use case reports to the user.</remarks>
internal sealed class PdfTextReader(int maxCharacters = ExtractionLimits.MaxCharacters) : IFormatTextReader
{
    /// <summary>The PDF standard lets readers accept the header anywhere in the first 1024 bytes.</summary>
    private const int HeaderSearchBytes = 1024;

    private const string NotPdf = "The file is not a PDF, although its name ends in .pdf.";
    private const string Protected = "The PDF is password-protected. Remove the password and upload it again.";
    private const string Damaged = "The PDF is damaged and cannot be read.";

    private static ReadOnlySpan<byte> Signature => "%PDF-"u8;

    public bool CanRead(DocumentKind kind) => kind == DocumentKind.Pdf;

    public IReadOnlyList<ExtractedSection> Read(Stream content, CancellationToken cancellationToken)
    {
        if (!HasPdfHeader(content))
        {
            throw new UnreadableFileException(NotPdf);
        }

        try
        {
            using var document = PdfDocument.Open(content);
            var sections = new List<ExtractedSection>(document.NumberOfPages);
            var characters = 0L;
            foreach (var page in document.GetPages())
            {
                cancellationToken.ThrowIfCancellationRequested();
                var text = ContentOrderTextExtractor.GetText(page);
                characters += text.Length;
                if (characters > maxCharacters)
                {
                    throw new UnreadableFileException(string.Create(
                        CultureInfo.InvariantCulture,
                        $"The PDF has more than {maxCharacters:N0} characters of text. Split it into smaller files."));
                }

                sections.Add(new ExtractedSection(page.Number, text));
            }

            return sections;
        }
        catch (PdfDocumentEncryptedException exception)
        {
            throw new UnreadableFileException(Protected, exception);
        }
        catch (Exception exception) when (exception is not (UnreadableFileException or OperationCanceledException))
        {
            // PdfPig throws many exception types for broken files; for the user they all mean "damaged".
            throw new UnreadableFileException(Damaged, exception);
        }
    }

    private static bool HasPdfHeader(Stream content)
    {
        Span<byte> start = stackalloc byte[HeaderSearchBytes];
        var read = content.ReadAtLeast(start, HeaderSearchBytes, throwOnEndOfStream: false);
        content.Position = 0;
        return start[..read].IndexOf(Signature) >= 0;
    }
}
