using System.Text;
using PrivateAI.Knowledge.Application;
using PrivateAI.Knowledge.Domain;

namespace PrivateAI.RAG.Extraction;

/// <summary>
/// Reads .txt and .md files. Text files carry no signature, so "is this really text" means: valid
/// UTF-8 (or UTF-16 with a byte order mark) and no NUL bytes, which only binary files contain.
/// </summary>
internal sealed class PlainTextReader : IFormatTextReader
{
    private const string NotUtf8 = "The text file is not valid UTF-8. Save it as UTF-8 and upload it again.";
    private const string Binary = "The file contains binary data, so it is not a plain text file. If it is text, save it as UTF-8.";

    // Strict decoders: invalid bytes throw instead of silently becoming '�'.
    private static readonly Encoding StrictUtf8 = new UTF8Encoding(encoderShouldEmitUTF8Identifier: false, throwOnInvalidBytes: true);
    private static readonly Encoding StrictUtf16LittleEndian = new UnicodeEncoding(bigEndian: false, byteOrderMark: false, throwOnInvalidBytes: true);
    private static readonly Encoding StrictUtf16BigEndian = new UnicodeEncoding(bigEndian: true, byteOrderMark: false, throwOnInvalidBytes: true);

    public bool CanRead(DocumentKind kind) => kind is DocumentKind.PlainText or DocumentKind.Markdown;

    public IReadOnlyList<ExtractedSection> Read(Stream content, CancellationToken cancellationToken)
    {
        using var buffer = new MemoryStream();
        content.CopyTo(buffer);
        var bytes = buffer.GetBuffer().AsSpan(0, (int)buffer.Length);

        var (encoding, byteOrderMarkLength) = DetectEncoding(bytes);
        string text;
        try
        {
            text = encoding.GetString(bytes[byteOrderMarkLength..]);
        }
        catch (DecoderFallbackException exception)
        {
            throw new UnreadableFileException(NotUtf8, exception);
        }

        return text.Contains('\0', StringComparison.Ordinal)
            ? throw new UnreadableFileException(Binary)
            : [new ExtractedSection(PageNumber: null, text)];
    }

    private static (Encoding Encoding, int ByteOrderMarkLength) DetectEncoding(ReadOnlySpan<byte> bytes) => bytes switch
    {
        [0xEF, 0xBB, 0xBF, ..] => (StrictUtf8, 3),
        [0xFF, 0xFE, ..] => (StrictUtf16LittleEndian, 2),
        [0xFE, 0xFF, ..] => (StrictUtf16BigEndian, 2),
        _ => (StrictUtf8, 0),
    };
}
